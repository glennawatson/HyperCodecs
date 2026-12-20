// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if ANDROID
using System.Text;
using Android.App;
using Android.OS;
using Microsoft.Testing.Platform.Extensions;
using Microsoft.Testing.Platform.Extensions.Messages;

namespace HyperCodecs.Tests;

/// <summary>
/// Sends each test the testing platform reports as an instrumentation status, in the form the Android SDK's test runner reads and passes
/// back to <c>dotnet test</c>, and counts the outcomes.
/// </summary>
internal sealed class AndroidTestStatusReporter : IDataConsumer
{
    /// <summary>The outcome of a passed test.</summary>
    internal const string Passed = "passed";

    /// <summary>The outcome of a failed test.</summary>
    internal const string Failed = "failed";

    /// <summary>The outcome of a skipped test.</summary>
    internal const string Skipped = "skipped";

    /// <summary>The status event of a test that finished.</summary>
    private const string FinishEvent = "finish";

    /// <summary>The data this reporter reads.</summary>
    private static readonly Type[] ConsumedTypes = [typeof(TestNodeUpdateMessage)];

    /// <summary>The instrumentation that sends the statuses.</summary>
    private readonly Instrumentation _instrumentation;

    /// <summary>The number of passed tests.</summary>
    private int _passed;

    /// <summary>The number of failed tests.</summary>
    private int _failed;

    /// <summary>The number of skipped tests.</summary>
    private int _skipped;

    /// <summary>Initializes a new instance of the <see cref="AndroidTestStatusReporter"/> class.</summary>
    /// <param name="instrumentation">The instrumentation that sends the statuses.</param>
    internal AndroidTestStatusReporter(Instrumentation instrumentation) => _instrumentation = instrumentation;

    /// <inheritdoc/>
    public Type[] DataTypesConsumed => ConsumedTypes;

    /// <inheritdoc/>
    public string Uid => nameof(AndroidTestStatusReporter);

    /// <inheritdoc/>
    public string Version => "1.0.0";

    /// <inheritdoc/>
    public string DisplayName => "Android instrumentation status reporter";

    /// <inheritdoc/>
    public string Description => "Reports each test as an Android instrumentation status.";

    /// <summary>Gets the number of passed tests.</summary>
    internal int PassedCount => Volatile.Read(ref _passed);

    /// <summary>Gets the number of failed tests.</summary>
    internal int FailedCount => Volatile.Read(ref _failed);

    /// <summary>Gets the number of skipped tests.</summary>
    internal int SkippedCount => Volatile.Read(ref _skipped);

    /// <inheritdoc/>
    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    /// <inheritdoc/>
    public Task ConsumeAsync(IDataProducer dataProducer, IData value, CancellationToken cancellationToken)
    {
        if (value is TestNodeUpdateMessage message)
        {
            Report(message.TestNode);
        }

        return Task.CompletedTask;
    }

    /// <summary>Maps a test state to the instrumentation status event.</summary>
    /// <param name="state">The test state.</param>
    /// <returns>The status event, or <see langword="null"/> when the state is not reported.</returns>
    private static string EventFor(TestNodeStateProperty state) => state switch
    {
        DiscoveredTestNodeStateProperty => "discovered",
        InProgressTestNodeStateProperty => "start",
        _ => FinishEvent,
    };

    /// <summary>Maps a test state to the outcome of a finished test.</summary>
    /// <param name="state">The test state.</param>
    /// <returns>The outcome, or <see langword="null"/> when the test has not finished.</returns>
    private static string? OutcomeFor(TestNodeStateProperty state) => state switch
    {
        DiscoveredTestNodeStateProperty or InProgressTestNodeStateProperty => null,
        PassedTestNodeStateProperty => Passed,
        SkippedTestNodeStateProperty => Skipped,

        // Failed, error, timeout and cancellation all finish the test without passing it.
        _ => Failed,
    };

    /// <summary>Gets the exception a failed test reports.</summary>
    /// <param name="state">The test state.</param>
    /// <returns>The exception, or <see langword="null"/> when the state carries none.</returns>
    private static Exception? ExceptionOf(TestNodeStateProperty state) => state switch
    {
        FailedTestNodeStateProperty failed => failed.Exception,
        ErrorTestNodeStateProperty error => error.Exception,
        TimeoutTestNodeStateProperty timeout => timeout.Exception,
        _ => null,
    };

    /// <summary>Encodes a message as Base64 UTF-8, since a status value cannot hold line breaks.</summary>
    /// <param name="text">The message.</param>
    /// <returns>The encoded message.</returns>
    private static string Encode(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    /// <summary>Adds the failure message and stack trace of a failed test to its status.</summary>
    /// <param name="status">The status.</param>
    /// <param name="state">The test state.</param>
    private static void AddFailure(Bundle status, TestNodeStateProperty state)
    {
        var exception = ExceptionOf(state);
        if ((state.Explanation ?? exception?.Message) is { } message)
        {
            status.PutString("message-b64", Encode(message));
        }

        if (exception?.StackTrace is { } stack)
        {
            status.PutString("stack-b64", Encode(stack));
        }
    }

    /// <summary>Counts a test's outcome and sends its status.</summary>
    /// <param name="node">The test node.</param>
    private void Report(TestNode node)
    {
        if (node.Properties.SingleOrDefault<TestNodeStateProperty>() is not { } state)
        {
            return;
        }

        var outcome = OutcomeFor(state);
        Count(outcome);
        var status = new Bundle();
        status.PutString("event", EventFor(state));
        status.PutString("test", node.Uid.Value);
        status.PutString("name", node.DisplayName);
        if (node.Properties.SingleOrDefault<TestMethodIdentifierProperty>() is { } method)
        {
            status.PutString("class", string.IsNullOrEmpty(method.Namespace) ? method.TypeName : $"{method.Namespace}.{method.TypeName}");
        }

        if (outcome is not null)
        {
            status.PutString("outcome", outcome);
            AddFailure(status, state);
        }

        _instrumentation.SendStatus(0, status);
    }

    /// <summary>Adds a finished test to its total.</summary>
    /// <param name="outcome">The test's outcome, or <see langword="null"/> when it has not finished.</param>
    private void Count(string? outcome)
    {
        switch (outcome)
        {
            case Passed:
            {
                _ = Interlocked.Increment(ref _passed);
                break;
            }

            case Failed:
            {
                _ = Interlocked.Increment(ref _failed);
                break;
            }

            case Skipped:
            {
                _ = Interlocked.Increment(ref _skipped);
                break;
            }
        }
    }
}
#endif
