// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST
using System.Runtime.InteropServices;
using Foundation;
using HyperCodecs.Platform.Apple.Tests;
using Microsoft.Testing.Platform.Builder;
using Microsoft.Win32.SafeHandles;

namespace HyperCodecs.Tests;

/// <summary>
/// Runs the TUnit tests from an app delegate and exits the process with the result. The app's run loop keeps the process alive, so the
/// run always ends with an exit. <c>dotnet test</c> starts the app with its arguments; on a simulator the Apple SDK's launcher starts it
/// with none and reads the results from its output.
/// </summary>
internal static class AppleTestRunner
{
    /// <summary>The folder for the TRX report inside the app's documents.</summary>
    private const string ResultsFolder = "TestResults";

    /// <summary>The exit code when the test run could not start.</summary>
    private const int RunFailed = 1;

    /// <summary>The file descriptor of standard output.</summary>
    private const int StandardOutput = 1;

    /// <summary>Runs the tests in this process and exits with the testing platform's exit code.</summary>
    /// <returns>A task that never completes normally, since the process exits.</returns>
    internal static async Task RunAsync()
    {
        // Console goes to NSLog on UIKit platforms, which simctl launch --console does not capture, so write to the real stdout.
        var standardOutput = new StreamWriter(new FileStream(new SafeFileHandle(StandardOutput, false), FileAccess.Write)) { AutoFlush = true };
        await using (standardOutput.ConfigureAwait(false))
        {
            await RunAsync(new(standardOutput)).ConfigureAwait(false);
        }
    }

    /// <summary>Gets the testing platform arguments: those the app was started with, plus the TRX report the first launch adds.</summary>
    /// <param name="trxPath">The TRX report's path when this launch adds it; otherwise <see langword="null"/>.</param>
    /// <returns>The arguments.</returns>
    /// <exception cref="InvalidDataException">The app bundle lacks its shared test configuration.</exception>
    private static string[] ArgumentsFor(out string? trxPath)
    {
        var launch = Environment.GetCommandLineArgs() is [_, .. var rest] ? rest : [];
        const string ConfigOption = "--config-file";
        if (Array.IndexOf(launch, ConfigOption) < 0)
        {
            var config = NSBundle.MainBundle.PathForResource("testconfig", "json")
                ?? throw new InvalidDataException("The simulator app is missing testconfig.json.");
            launch = [.. launch, ConfigOption, config];
        }

        // The testing platform relaunches the app with these options already present.
        if (Array.IndexOf(launch, "--results-directory") >= 0)
        {
            trxPath = null;
            return launch;
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var results = Path.Combine(documents.Length > 0 ? documents : Path.GetTempPath(), ResultsFolder);

        // macOS and Mac Catalyst share the runner's Documents folder, so each run names its report after its platform and process.
        // The name is chosen here so its path can be reported before the run.
        var trxFileName = $"results-{RuntimeInformation.RuntimeIdentifier}-{Environment.ProcessId}.trx";
        trxPath = Path.Combine(results, trxFileName);

        // The diagnostic log is written synchronously so it still shows the last test that ran when the app dies mid-run.
        return
        [
            .. launch,
            "--results-directory", results,
            "--report-trx", "--report-trx-filename", trxFileName,
            "--diagnostic", "--diagnostic-synchronous-write", "--diagnostic-output-directory", results,
            "--progress", "off", "--no-ansi",
        ];
    }

    /// <summary>Runs the tests in this process, reports them and exits with the testing platform's exit code.</summary>
    /// <param name="reporter">Writes the results the launcher reads.</param>
    /// <returns>A task that never completes normally, since the process exits.</returns>
    private static async Task RunAsync(AppleTestOutputReporter reporter)
    {
        try
        {
            var arguments = ArgumentsFor(out var trxPath);

            // The simulator console can drop the output written just before the process exits. Reporting the TRX path first lets the
            // launcher read the results from the report even when the closing lines are lost.
            if (trxPath is not null)
            {
                reporter.WriteResultsPath(trxPath);
            }

            var builder = await TestApplication.CreateBuilderAsync(arguments).ConfigureAwait(false);
            builder.AddSelfRegisteredExtensions(arguments);
            builder.TestHost.AddDataConsumer(_ => reporter);
            using var application = await builder.BuildAsync().ConfigureAwait(false);
            var exitCode = await application.RunAsync().ConfigureAwait(false);
            reporter.WriteTotals();
            Environment.Exit(exitCode);
        }
        catch (Exception exception)
        {
            // The app's run loop keeps the process alive, so a failure must still exit or the launcher waits until it times out.
            reporter.WriteError($"The test run failed to start: {exception}");
            Environment.Exit(RunFailed);
        }
    }
}
#endif
