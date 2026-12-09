// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST || APPKIT_TEST_HOST
using System.Globalization;
using Microsoft.Testing.Platform.Extensions;
using Microsoft.Testing.Platform.Extensions.Messages;

namespace HyperCodecs.Tests;

/// <summary>
/// Writes each finished test, and then the totals and the TRX report, in the form the Apple SDK's launcher reads from the app's output.
/// On a simulator the launcher starts the app itself and builds the <c>dotnet test</c> results only from these lines.
/// </summary>
internal sealed class AppleTestOutputReporter : IDataConsumer
{
    /// <summary>The start of a line that sets one of the run's results.</summary>
    private const string ResultPrefix = "TEST_RESULT: ";

    /// <summary>The data this reporter reads.</summary>
    private static readonly Type[] ConsumedTypes = [typeof(TestNodeUpdateMessage), typeof(SessionFileArtifact)];

    /// <summary>The app's output, which the launcher reads.</summary>
    private readonly TextWriter _output;

    /// <summary>The number of passed tests.</summary>
    private int _passed;

    /// <summary>The number of failed tests.</summary>
    private int _failed;

    /// <summary>The number of skipped tests.</summary>
    private int _skipped;

    /// <summary>Initializes a new instance of the <see cref="AppleTestOutputReporter"/> class.</summary>
    /// <param name="output">The app's output, which the launcher reads.</param>
    internal AppleTestOutputReporter(TextWriter output) => _output = output;

    /// <inheritdoc/>
    public Type[] DataTypesConsumed => ConsumedTypes;

    /// <inheritdoc/>
    public string Uid => nameof(AppleTestOutputReporter);

    /// <inheritdoc/>
    public string Version => "1.0.0";

    /// <inheritdoc/>
    public string DisplayName => "Apple launcher output reporter";

    /// <inheritdoc/>
    public string Description => "Writes test results in the form the Apple SDK's launcher reads.";

    /// <inheritdoc/>
    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    /// <inheritdoc/>
    public Task ConsumeAsync(IDataProducer dataProducer, IData value, CancellationToken cancellationToken)
    {
        switch (value)
        {
            case TestNodeUpdateMessage message:
            {
                Report(message.TestNode);
                break;
            }

            case SessionFileArtifact artifact when artifact.FileInfo.Extension.Equals(".trx", StringComparison.OrdinalIgnoreCase):
            {
                WriteResultsPath(artifact.FileInfo.FullName);
                break;
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Writes the totals once the run has finished.</summary>
    internal void WriteTotals()
    {
        WriteResult("passed", Volatile.Read(ref _passed).ToString(CultureInfo.InvariantCulture));
        WriteResult("failed", Volatile.Read(ref _failed).ToString(CultureInfo.InvariantCulture));
        WriteResult("skipped", Volatile.Read(ref _skipped).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Writes the path of the TRX report the launcher reads the results from.</summary>
    /// <param name="path">The report's path.</param>
    internal void WriteResultsPath(string path) => WriteResult("resultsPath", path);

    /// <summary>Writes why the run failed to start.</summary>
    /// <param name="message">The failure.</param>
    internal void WriteError(string message) => WriteResult("error", message.ReplaceLineEndings(" "));

    /// <summary>Gets the line tag of a finished test.</summary>
    /// <param name="state">The test state.</param>
    /// <returns>The tag, or <see langword="null"/> when the test has not finished.</returns>
    private static string? TagFor(TestNodeStateProperty state) => state switch
    {
        DiscoveredTestNodeStateProperty or InProgressTestNodeStateProperty => null,
        PassedTestNodeStateProperty => "[PASSED] ",
        SkippedTestNodeStateProperty => "[SKIPPED] ",

        // Failed, error, timeout and cancellation all finish the test without passing it.
        _ => "[FAILED] ",
    };

    /// <summary>Writes one result line.</summary>
    /// <param name="key">The result's name.</param>
    /// <param name="value">The result's value.</param>
    private void WriteResult(string key, string value) => _output.WriteLine($"{ResultPrefix}{key}={value}");

    /// <summary>Counts a finished test and writes its line.</summary>
    /// <param name="node">The test node.</param>
    private void Report(TestNode node)
    {
        if (node.Properties.SingleOrDefault<TestNodeStateProperty>() is not { } state || TagFor(state) is not { } tag)
        {
            return;
        }

        _ = state switch
        {
            PassedTestNodeStateProperty => Interlocked.Increment(ref _passed),
            SkippedTestNodeStateProperty => Interlocked.Increment(ref _skipped),
            _ => Interlocked.Increment(ref _failed),
        };

        var name = node.Properties.SingleOrDefault<TestMethodIdentifierProperty>() is { } method
            ? $"{method.Namespace}.{method.TypeName}.{method.MethodName}"
            : node.DisplayName;
        _output.WriteLine($"{tag}{name}");
    }
}
#endif
