// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Audio;
using HyperCodecs.Platform.Audio.Apple;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks the Audio Toolbox output.</summary>
public sealed class MacAudioOutputsTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels of the test stream.</summary>
    private const int Channels = 2;

    /// <summary>The samples of a tenth of a second of the test stream.</summary>
    private const int ShortWrite = SampleRate / 10 * Channels;

    /// <summary>The samples of ten seconds of the test stream, far more than the output's buffers hold.</summary>
    private const int LongWrite = ShortWrite * 100;

    /// <summary>The milliseconds before the long write is cancelled.</summary>
    private const int CancelAfterMilliseconds = 100;

    /// <summary>The package gives the Audio Toolbox output.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_GivesTheAudioQueueOutput()
    {
        using var output = PlatformAudioOutputs.Create();

        await Assert.That(output).IsTypeOf<AudioQueueStreamingOutput>();
    }

    /// <summary>An output that was never started has no latency, writes nothing and closes without effect.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NeverStarted_WritesNothing()
    {
        using var output = new AudioQueueStreamingOutput();

        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(new float[ShortWrite], CancellationToken.None)).IsFalse();
        output.Flush();
        output.Close();
        output.Close();
    }

    /// <summary>With an output device, the output plays, flushes, restarts, stops waiting when cancelled and closes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithADevice_PlaysSilence()
    {
        using var output = new AudioQueueStreamingOutput();
        if (!output.IsAvailable)
        {
            Skip.Test("This machine has no audio output device.");
        }

        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        await Assert.That(output.Write(new float[ShortWrite], CancellationToken.None)).IsTrue();
        output.Flush();
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        using var cancel = new CancellationTokenSource(CancelAfterMilliseconds);
        await Assert.That(output.Write(new float[LongWrite], cancel.Token)).IsFalse();
        output.Close();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
    }
}
