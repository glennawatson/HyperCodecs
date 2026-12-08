#!/usr/bin/env -S dotnet run --file
#:property TargetFramework=net11.0
#:property IsAotCompatible=false
#:property PublishAot=false
#:include ScriptProcess.cs

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Scripts;

if (args.Contains("--help"))
{
    Console.WriteLine(
        "dotnet run --file src/tools/AuditAllocations.cs -- [benchmark filters]");
    return 0;
}

using var cancellation = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

var token = cancellation.Token;

var filters = new List<string>();

foreach (var argument in args)
{
    if (argument == "--filter")
    {
        continue;
    }

    // A filter is passed on to the benchmark harness, so one that looks like an option would be read as one.
    if (argument.StartsWith('-'))
    {
        throw new ArgumentException($"'{argument}' is not a benchmark filter; filters cannot start with a dash. Run this script from the checkout you want to audit.", nameof(args));
    }

    filters.Add(argument);
}

const string framework = "net11.0";

// Build and run only the checkout that supplies this script, not a path selected by an argument.
var root = ScriptProcess.Root();

var project = Path.Combine(root, "src", "benchmarks", "HyperCodecs.Benchmarks");

var projectFile = Path.Combine(project, "HyperCodecs.Benchmarks.csproj");

if (!File.Exists(projectFile))
{
    throw new FileNotFoundException("The checkout has no HyperCodecs.Benchmarks project.", projectFile);
}

var output = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".cache",
    "hypercodecs",
    "allocation-audits",
    Guid.NewGuid().ToString("N"));

_ = Directory.CreateDirectory(output);

Console.WriteLine($"Allocation evidence: {output}");

var build = await ScriptProcess.RunAsync(
    ScriptProcess.Dotnet,
    [
        "build",
        projectFile,
        "-c",
        "Release",
        "-f",
        framework,
        "-m:1",
        "/nr:false",
        "/p:UseSharedCompilation=false",
        "-v",
        "q",
        "-clp:ErrorsOnly",
        "--nologo"],
    root,
    token);

if (build != 0)
{
    return build;
}

if (filters.Count == 0)
{
    filters.Add("*");
}

var environment = new Dictionary<string, string?>
{
    ["DOTNET_EnableEventPipe"] = "1",
    ["DOTNET_EventPipeOutputPath"] = Path.Combine(output, "alloc-{pid}.nettrace"),
    ["DOTNET_EventPipeConfig"] = "Microsoft-Windows-DotNETRuntime:0x412A0011:5,HyperCodecs.AllocationHarness:0xFFFFFFFFFFFFFFFF:5",
};

var harness = await ScriptProcess.RunAsync(
    ScriptProcess.Dotnet,
    [
        Path.Combine(project, "bin", "Release", framework, "HyperCodecs.Benchmarks.dll"),
        "--alloc",
        "--filter",
        ..filters],
    root,
    token,
    environment);

if (Directory.GetFiles(output, "*.nettrace").Length == 0)
{
    Console.Error.WriteLine("No benchmark produced an allocation trace; nothing was measured.");
    return 1;
}

var audit = await ScriptProcess.RunAsync(
    ScriptProcess.Dotnet,
    [
        "run",
        "--file",
        Path.Combine(root, "src", "tools", "AllocationAudit.cs"),
        "--",
        output,
        Path.Combine(root, "src", "benchmarks", "allocations-explained.json")],
    root,
    token);

return harness == 0 ? audit : harness;
