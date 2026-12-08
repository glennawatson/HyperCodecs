// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST
using Foundation;
using HyperCodecs.Platform.Apple.Tests;
using Microsoft.Testing.Platform.Builder;
using Microsoft.Win32.SafeHandles;
using UIKit;

namespace HyperCodecs.Tests;

/// <summary>
/// Runs the TUnit tests once the app has launched and exits with the result. On Mac Catalyst <c>dotnet test</c> starts the app with its
/// arguments; on a simulator the Apple SDK's launcher starts it with none and reads the results from its output.
/// </summary>
[Register(nameof(AppleTestAppDelegate))]
internal sealed class AppleTestAppDelegate : UIApplicationDelegate
{
    /// <summary>The folder for the TRX report inside the app's documents.</summary>
    private const string ResultsFolder = "TestResults";

    /// <summary>The exit code when the test run could not start.</summary>
    private const int RunFailed = 1;

    /// <summary>The file descriptor of standard output.</summary>
    private const int StandardOutput = 1;

    /// <inheritdoc/>
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        // UIKit waits for this method, so the tests run on the thread pool and exit the process when they finish.
        _ = Task.Run(RunAsync);
        return true;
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

    /// <summary>Runs the tests in this process and exits with the testing platform's exit code.</summary>
    /// <returns>A task that never completes normally, since the process exits.</returns>
    private static async Task RunAsync()
    {
        // Console goes to NSLog on UIKit platforms, which simctl launch --console does not capture, so write to the real stdout.
        var standardOutput = new StreamWriter(new FileStream(new SafeFileHandle(StandardOutput, false), FileAccess.Write)) { AutoFlush = true };
        await using (standardOutput.ConfigureAwait(false))
        {
            await RunAsync(new(standardOutput)).ConfigureAwait(false);
        }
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
            // UIApplication.Main keeps the process alive, so a failure must still exit or the launcher waits until it times out.
            reporter.WriteError($"The test run failed to start: {exception}");
            Environment.Exit(RunFailed);
        }
    }
}
#endif
