// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests the threads that decode pictures in the background.</summary>
public sealed class FrameWorkersTests
{
    /// <summary>The tokens that let threads run.</summary>
    private const int TokenCount = 1;

    /// <summary>The number of threads.</summary>
    private const int ThreadCount = 2;

    /// <summary>The job that the tests run.</summary>
    private const string Job = "job";

    /// <summary>The seconds that the jobs are given to run.</summary>
    private const int Seconds = 7;

    /// <summary>Checks that a pool that is disposed twice stops once, and refuses jobs afterwards.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Dispose_CalledTwice_StopsOnceAndRefusesJobs()
    {
        var workers = new FrameWorkers<string, string>(ThreadCount, new(TokenCount), static () => string.Empty, static (_, _) => { }, "test");
        await Assert.That(workers.Count).IsEqualTo(ThreadCount);
        workers.Dispose();
        workers.Dispose();
        await Assert.That(() => workers.Submit(Job)).ThrowsExactly<ObjectDisposedException>();
    }

    /// <summary>Checks that a pool runs the jobs it is given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Submit_Jobs_RunsEveryJob()
    {
        var done = new CountdownEvent(ThreadCount);
        using var workers = new FrameWorkers<string, string>(ThreadCount, new(TokenCount), static () => string.Empty, (_, _) => done.Signal(), "test");
        workers.Submit(Job);
        workers.Submit(Job);
        await Assert.That(done.Wait(TimeSpan.FromSeconds(Seconds))).IsTrue();
    }

    /// <summary>Checks that taking a job from an empty queue does nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RunNext_EmptyQueue_ReturnsFalse()
    {
        using var tokens = new WorkTokens(TokenCount);
        var ran = false;
        await Assert.That(FrameWorkers<string, string>.RunNext(new(), tokens, (_, _) => ran = true, string.Empty)).IsFalse();
        await Assert.That(ran).IsFalse();
    }
}
