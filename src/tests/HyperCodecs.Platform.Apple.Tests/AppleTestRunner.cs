// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST || APPKIT_TEST_HOST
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
    /// <returns>The arguments.</returns>
    private static string[] ArgumentsFor()
    {
        var launch = Environment.GetCommandLineArgs() is [_, .. var rest] ? rest : [];

        // The testing platform relaunches the app with these options already present.
        if (launch.Contains("--results-directory"))
        {
            return launch;
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var results = Path.Combine(documents.Length > 0 ? documents : Path.GetTempPath(), ResultsFolder);
        return [.. launch, "--results-directory", results, "--report-trx", "--no-progress", "--no-ansi"];
    }

    /// <summary>Runs the tests in this process, reports them and exits with the testing platform's exit code.</summary>
    /// <param name="reporter">Writes the results the launcher reads.</param>
    /// <returns>A task that never completes normally, since the process exits.</returns>
    private static async Task RunAsync(AppleTestOutputReporter reporter)
    {
        try
        {
            var arguments = ArgumentsFor();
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
