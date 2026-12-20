// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Audio;
using HyperCodecs.Platform.Audio.AndroidMedia;
using TUnit.Core.Enums;

namespace HyperCodecs.Tests;

/// <summary>Checks the AAudio output lifecycle and playback on Android devices.</summary>
public sealed class AAudioStreamingOutputTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels of the stereo test stream.</summary>
    private const int Stereo = 2;

    /// <summary>The channels of the 5.1 test stream.</summary>
    private const int FivePointOne = 6;

    /// <summary>A channel count the output does not play.</summary>
    private const int Unplayed = 3;

    /// <summary>The seconds of silence the tests play.</summary>
    private const double Seconds = 0.1;

    /// <summary>An output that was never started has no latency, writes nothing and closes without effect.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NeverStarted_HasNoLatencyAndWritesNothing()
    {
        using var output = PlatformAudioOutputs.Create()!;

        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(Stereo), CancellationToken.None)).IsFalse();
        output.Flush();
        output.Close();
        output.Close();
    }

    /// <summary>A channel count the output does not play is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Start_ChannelCountNotPlayed_IsRefused()
    {
        using var output = new AAudioStreamingOutput<NativeMethods>();

        await Assert.That(output.Start(SampleRate, Unplayed)).IsFalse();
    }

    /// <summary>Partial writes advance by whole frames and flushing clears buffered latency.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PartialWrites_AdvanceAndFlush()
    {
        using var output = new AAudioStreamingOutput<SimulatedAAudio>();
        await Assert.That(output.Start(0, Stereo)).IsFalse();
        await Assert.That(output.Start(SampleRate, Unplayed)).IsFalse();
        await Assert.That(output.Start(1, Stereo)).IsFalse();
        await Assert.That(output.Start(SampleRate, Stereo)).IsTrue();
        const int UnsupportedRate = 4_000;
        await Assert.That(output.Start(UnsupportedRate, Stereo)).IsFalse();
        await Assert.That(output.Write([0, 0], CancellationToken.None)).IsFalse();
        await Assert.That(output.Start(SampleRate, Stereo)).IsTrue();
        await Assert.That(output.Write([0], CancellationToken.None)).IsFalse();
        await Assert.That(output.Write([0, 0], new(true))).IsFalse();
        await Assert.That(output.Write([0, 0, float.NaN, 0], CancellationToken.None)).IsFalse();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.FromSeconds(1.0 / SampleRate));
        output.Flush();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(Stereo), CancellationToken.None)).IsTrue();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.FromSeconds(Seconds));
        output.Close();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>Silence plays, the output flushes and restarts, and closing stops it.</summary>
    /// <param name="channels">The channels of the stream.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(Stereo)]
    [Arguments(FivePointOne)]
    [RunOn(OS.Android)]
    public async Task Start_Write_FlushAndClose_PlaySilence(int channels)
    {
        using var output = new AAudioStreamingOutput<NativeMethods>();
        await Assert.That(output.IsAvailable).IsTrue();
        if (!output.Start(SampleRate, channels))
        {
            Skip.Test("This device could not open an audio track for the format.");
        }

        await Assert.That(output.Write(Silence(channels), CancellationToken.None)).IsTrue();
        await Assert.That(output.Latency).IsGreaterThanOrEqualTo(TimeSpan.Zero);
        output.Flush();
        await Assert.That(output.Start(SampleRate, channels)).IsTrue();
        output.Close();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(channels), CancellationToken.None)).IsFalse();
    }

    /// <summary>A write with a token that is already cancelled gives up at once.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [RunOn(OS.Android)]
    public async Task Write_AlreadyCancelled_ReturnsFalse()
    {
        using var output = new AAudioStreamingOutput<NativeMethods>();
        if (!output.Start(SampleRate, Stereo))
        {
            Skip.Test("This device could not open an audio track for the format.");
        }

        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.That(output.Write(Silence(Stereo), cancel.Token)).IsFalse();
    }

    /// <summary>Makes silence for a number of seconds of a stream.</summary>
    /// <param name="channels">The channels.</param>
    /// <returns>The samples.</returns>
    private static float[] Silence(int channels) => new float[(int)(SampleRate * Seconds) * channels];
}
