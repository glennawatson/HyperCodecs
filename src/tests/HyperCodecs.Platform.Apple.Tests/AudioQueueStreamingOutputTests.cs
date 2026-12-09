// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if MACOS || IOS || TVOS || MACCATALYST
using HyperCodecs.Platform.Audio.Apple;

namespace HyperCodecs.Tests;

/// <summary>Checks the Core Audio output plays silence through the default device, as the other platforms' outputs do.</summary>
public sealed class AudioQueueStreamingOutputTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels of the test stream.</summary>
    private const int Channels = 2;

    /// <summary>The seconds of silence the tests play.</summary>
    private const double Seconds = 0.1;

    /// <summary>The milliseconds before the long write is cancelled.</summary>
    private const int CancelAfterMilliseconds = 100;

    /// <summary>How many times longer than the short play the cancelled write is.</summary>
    private const int LongRepeat = 100;

    /// <summary>An output that was never started has no latency, writes nothing and closes without effect.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NeverStarted_HasNoLatencyAndWritesNothing()
    {
        using var output = new AudioQueueStreamingOutput();

        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(Seconds), CancellationToken.None)).IsFalse();
        output.Flush();
        output.Close();
        output.Close();
    }

    /// <summary>Silence plays, the output flushes and restarts, and closing stops it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Start_Write_FlushAndClose_PlaySilence()
    {
        using var output = new AudioQueueStreamingOutput();
        SkipUnlessAvailable(output);

        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        await Assert.That(output.Write(Silence(Seconds), CancellationToken.None)).IsTrue();
        await Assert.That(output.Latency).IsGreaterThanOrEqualTo(TimeSpan.Zero);
        output.Flush();
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        output.Close();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(Seconds), CancellationToken.None)).IsFalse();
    }

    /// <summary>A write longer than the queue waits for the device and stops waiting when it is cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_LongerThanTheQueue_StopsWhenCancelled()
    {
        using var output = new AudioQueueStreamingOutput();
        SkipUnlessAvailable(output);
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        using var cancel = new CancellationTokenSource(CancelAfterMilliseconds);

        await Assert.That(output.Write(Silence(Seconds * LongRepeat), cancel.Token)).IsFalse();
    }

    /// <summary>A write with a token that is already cancelled gives up at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_AlreadyCancelled_ReturnsFalse()
    {
        using var output = new AudioQueueStreamingOutput();
        SkipUnlessAvailable(output);
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.That(output.Write(Silence(Seconds), cancel.Token)).IsFalse();
    }

    /// <summary>Makes silence for a number of seconds of the test stream.</summary>
    /// <param name="seconds">The seconds.</param>
    /// <returns>The samples.</returns>
    private static float[] Silence(double seconds) => new float[(int)(SampleRate * seconds) * Channels];

    /// <summary>Skips the test when the system has no audio output it can play through.</summary>
    /// <param name="output">The output.</param>
    private static void SkipUnlessAvailable(AudioQueueStreamingOutput output)
    {
#if IOS || TVOS
        // A simulator creates the queue, but on a runner with no audio hardware starting playback ends the test app
        // before any result is written, which takes the other tests' results with it.
        if (ObjCRuntime.Runtime.Arch == ObjCRuntime.Arch.SIMULATOR)
        {
            Skip.Test("A simulator cannot play through AudioQueue on a machine without audio hardware.");
        }
#endif

        if (!output.IsAvailable)
        {
            Skip.Test("This system has no audio output device.");
        }
    }
}
#endif
