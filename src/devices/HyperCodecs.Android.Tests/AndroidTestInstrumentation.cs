// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if ANDROID
using System.Diagnostics;
using Android.App;
using Android.OS;
using Android.Runtime;
using HyperCodecs.Platform.Android.Tests;
using Microsoft.Testing.Platform.Builder;

namespace HyperCodecs.Tests;

/// <summary>
/// Runs the TUnit tests inside the app when <c>dotnet test</c> starts it with <c>am instrument</c>, reports each test through
/// <see cref="AndroidTestStatusReporter"/>, and finishes with the totals and the TRX report the Android SDK's test runner reads.
/// </summary>
[Instrumentation(Name = "com.glennawatson.hypercodecs.platform.android.tests.AndroidTestInstrumentation")]
[DebuggerDisplay("Android instrumentation, list tests = {_listTests}")]
public sealed class AndroidTestInstrumentation : Instrumentation
{
    /// <summary>The argument <c>dotnet test --list-tests</c> passes to the instrumentation.</summary>
    private const string ListTestsArgument = "list-tests";

    /// <summary>The folder for the TRX report inside the app's files.</summary>
    private const string ResultsFolder = "TestResults";

    /// <summary>The file pattern of a TRX report.</summary>
    private const string TrxPattern = "*.trx";

    /// <summary>The folder of the test fixtures, both among the app's assets and under <see cref="AppContext.BaseDirectory"/>.</summary>
    private const string FixturesFolder = "Fixtures";

    /// <summary>Whether the run only lists the tests.</summary>
    private bool _listTests;

    /// <summary>Initializes a new instance of the <see cref="AndroidTestInstrumentation"/> class for the Java object that Android creates.</summary>
    /// <param name="handle">The Java object handle.</param>
    /// <param name="ownership">How the handle is owned.</param>
    public AndroidTestInstrumentation(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    /// <inheritdoc/>
    public override void OnCreate(Bundle? arguments)
    {
        base.OnCreate(arguments);
        _listTests = arguments?.GetString(ListTestsArgument) == "true";
        Start();
    }

    /// <inheritdoc/>
    public override void OnStart()
    {
        base.OnStart();

        // Android calls OnStart on the instrumentation thread and waits for Finish, which RunAsync always calls, so the task is not awaited.
        _ = RunAsync();
    }

    /// <summary>Gets the testing platform arguments for a run or a listing.</summary>
    /// <param name="listTests">Whether the run only lists the tests.</param>
    /// <param name="resultsDirectory">The folder for the TRX report.</param>
    /// <returns>The arguments.</returns>
    private static string[] ArgumentsFor(bool listTests, string resultsDirectory) => listTests
        ? ["--list-tests", "--no-progress", "--no-ansi"]
        : ["--results-directory", resultsDirectory, "--report-trx", "--no-progress", "--no-ansi"];

    /// <summary>Finds the TRX report a run wrote.</summary>
    /// <param name="resultsDirectory">The folder for the TRX report.</param>
    /// <returns>The report's path, or <see langword="null"/> when there is none.</returns>
    private static string? FindReport(string resultsDirectory)
    {
        if (!Directory.Exists(resultsDirectory))
        {
            return null;
        }

        using var reports = Directory.EnumerateFiles(resultsDirectory, TrxPattern).GetEnumerator();
        return reports.MoveNext() ? reports.Current : null;
    }

    /// <summary>Copies the fixtures the app carries as assets to the folder the tests open them from.</summary>
    /// <returns>A task that completes when every fixture is copied.</returns>
    private async Task CopyFixturesAsync()
    {
        if (Context?.Assets is not { } assets || await assets.ListAsync(FixturesFolder).ConfigureAwait(false) is not { } names)
        {
            return;
        }

        var target = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, FixturesFolder));
        foreach (var name in names)
        {
            await using var source = assets.Open(Path.Combine(FixturesFolder, name));
            await using var destination = File.Create(Path.Combine(target.FullName, name));
            await source.CopyToAsync(destination, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Runs or lists the tests in this process and finishes the instrumentation with the totals.</summary>
    /// <returns>A task that completes when the instrumentation has finished.</returns>
    private async Task RunAsync()
    {
        var results = new Bundle();
        try
        {
            var files = TargetContext?.GetExternalFilesDir(null)?.AbsolutePath ?? Path.GetTempPath();
            var resultsDirectory = Path.Combine(files, ResultsFolder);
            var arguments = ArgumentsFor(_listTests, resultsDirectory);
            await CopyFixturesAsync().ConfigureAwait(false);
            var reporter = new AndroidTestStatusReporter(this);
            var builder = await TestApplication.CreateBuilderAsync(arguments).ConfigureAwait(false);
            builder.AddSelfRegisteredExtensions(arguments);
            builder.TestHost.AddDataConsumer(_ => reporter);
            using (var application = await builder.BuildAsync().ConfigureAwait(false))
            {
                _ = await application.RunAsync().ConfigureAwait(false);
            }

            results.PutInt(AndroidTestStatusReporter.Passed, reporter.PassedCount);
            results.PutInt(AndroidTestStatusReporter.Failed, reporter.FailedCount);
            results.PutInt(AndroidTestStatusReporter.Skipped, reporter.SkippedCount);
            if (FindReport(resultsDirectory) is { } report)
            {
                results.PutString("resultsPath", report);
            }

            Finish(Result.Ok, results);
        }
        catch (Exception exception)
        {
            // Any failure must still finish the instrumentation, or am instrument waits until dotnet test times out.
            results.PutString("error", exception.ToString());
            Finish(Result.Canceled, results);
        }
    }
}
#endif
