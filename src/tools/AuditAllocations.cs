#!/usr/bin/env -S dotnet run --file
#:property TargetFramework=net11.0
#:property IsAotCompatible=false
#:property PublishAot=false
#:include ScriptProcess.cs

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using HyperCodecs.Scripts;

// Build once, measure all requested filters in one process, then explain the trace.
var toolRoot = ScriptProcess.Root();

if (args.Contains("--help"))
{
    Console.WriteLine(
        "dotnet run --file src/tools/AuditAllocations.cs -- [--root checkout] [benchmark filters]");
    return 0;
}

using var cancellation = new CancellationTokenSource();

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

var token = cancellation.Token;

var root = toolRoot;

var filters = new List<string>();

for (var index = 0; index < args.Length; index++)
{
    if (args[index] == "--root")
    {
        // --root is followed by the checkout's path.
        index++;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, args.Length, nameof(args));
        root = Path.GetFullPath(args[index]);
    }
    else if (args[index] != "--filter")
    {
        // A filter is passed on to the benchmark harness, so one that looks like an option would be read as one.
        if (args[index].StartsWith('-'))
        {
            throw new ArgumentException($"'{args[index]}' is not a benchmark filter; filters cannot start with a dash.", nameof(args));
        }

        filters.Add(args[index]);
    }
}

const string framework = "net11.0";

var project = Path.Combine(root, "src", "benchmarks", "HyperCodecs.Benchmarks");

// The audit builds and runs the benchmarks of the checkout it is given, so it only accepts a HyperCodecs checkout.
if (!File.Exists(Path.Combine(project, "HyperCodecs.Benchmarks.csproj")))
{
    throw new ArgumentException($"'{root}' is not a HyperCodecs checkout: it has no src/benchmarks/HyperCodecs.Benchmarks project.", nameof(args));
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
        Path.Combine(project, "HyperCodecs.Benchmarks.csproj"),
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
        Path.Combine(toolRoot, "src", "tools", "AllocationAudit.cs"),
        "--",
        output,
        Path.Combine(root, "src", "benchmarks", "allocations-explained.json")],
    root,
    token);

return harness == 0 ? audit : harness;
