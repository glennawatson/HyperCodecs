// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using HyperCodecs.Platform.Audio.Windows;

namespace HyperCodecs.Tests;

/// <summary>Checks the WASAPI output on the default device: the calls that need no device always, and playing silence when the system has one.</summary>
public sealed class WasapiStreamingAudioOutputTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels of the test stream.</summary>
    private const int Channels = 2;

    /// <summary>The seconds of silence the short tests play, less than the device buffer.</summary>
    private const double ShortSeconds = 0.05;

    /// <summary>The seconds of silence the long test plays, more than the device buffer so a write must wait.</summary>
    private const double LongSeconds = 0.6;

    /// <summary>How many times longer than the long play the cancelled write is, so it is still waiting when it is cancelled.</summary>
    private const int LongRepeat = 10;

    /// <summary>The milliseconds before the long write is cancelled.</summary>
    private const int CancelAfterMilliseconds = 100;

    /// <summary>The longest the long write may take to notice it was cancelled.</summary>
    private const int CancelLimitMilliseconds = 5_000;

    /// <summary>The number of samples in a frame short of a whole frame.</summary>
    private const int PartialFrame = 1;

    /// <summary>An output that was never started has no latency, writes nothing and closes without effect.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task NeverStarted_HasNoLatencyAndWritesNothing()
    {
        using var output = new WasapiStreamingAudioOutput();

        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(ShortSeconds), CancellationToken.None)).IsFalse();
        output.Flush();
        output.Close();
        output.Close();
    }

    /// <summary>An empty write succeeds without touching the device.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_NothingToWrite_Succeeds()
    {
        using var output = new WasapiStreamingAudioOutput();

        await Assert.That(output.Write([], CancellationToken.None)).IsTrue();
    }

    /// <summary>A write with a token that is already cancelled gives up at once.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_AlreadyCancelled_ReturnsFalse()
    {
        using var output = new WasapiStreamingAudioOutput();
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        await Assert.That(output.Write(Silence(ShortSeconds), cancel.Token)).IsFalse();
    }

    /// <summary>A stream the device cannot take, such as one with no channels, does not start.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Start_FormatTheDeviceRefuses_ReturnsFalse()
    {
        using var output = new WasapiStreamingAudioOutput();
        SkipUnlessAvailable(output);

        await Assert.That(output.Start(SampleRate, 0)).IsFalse();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
    }

    /// <summary>Silence plays through the device, the latency counts what is queued, and the output flushes, restarts and closes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Start_Write_FlushAndClose_PlaySilence()
    {
        using var output = new WasapiStreamingAudioOutput();
        SkipUnlessAvailable(output);

        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        await Assert.That(output.Write(Silence(ShortSeconds), CancellationToken.None)).IsTrue();
        await Assert.That(output.Latency).IsGreaterThanOrEqualTo(TimeSpan.Zero);
        output.Flush();
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        await Assert.That(output.Write(Silence(ShortSeconds), CancellationToken.None)).IsTrue();
        output.Close();
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(Silence(ShortSeconds), CancellationToken.None)).IsFalse();
    }

    /// <summary>A write that is part of a frame short plays the whole frames and leaves the rest.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_PartialFrameAtTheEnd_LeavesNoSpin()
    {
        using var output = new WasapiStreamingAudioOutput();
        SkipUnlessAvailable(output);
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        using var cancel = new CancellationTokenSource(CancelAfterMilliseconds);

        var written = output.Write(new float[PartialFrame], cancel.Token);

        await Assert.That(written).IsFalse();
        await Assert.That(cancel.IsCancellationRequested).IsTrue();
    }

    /// <summary>A write longer than the device buffer waits for the device, and stops waiting when it is cancelled.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_LongerThanTheBuffer_WaitsAndStopsWhenCancelled()
    {
        using var output = new WasapiStreamingAudioOutput();
        SkipUnlessAvailable(output);
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        using var cancel = new CancellationTokenSource(CancelAfterMilliseconds);
        var samples = Silence(LongSeconds * LongRepeat);

        var written = output.Write(samples, cancel.Token);

        await Assert.That(written).IsFalse();
    }

    /// <summary>A long write that is not cancelled plays to the end, waiting for the device as it goes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_LongerThanTheBuffer_PlaysToTheEnd()
    {
        using var output = new WasapiStreamingAudioOutput();
        SkipUnlessAvailable(output);
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        using var cancel = new CancellationTokenSource(CancelLimitMilliseconds);

        await Assert.That(output.Write(Silence(LongSeconds), cancel.Token)).IsTrue();
    }

    /// <summary>Whether the output reports a device agrees with whether a stream can start on it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IsAvailable_AgreesWithStart()
    {
        using var output = new WasapiStreamingAudioOutput();

        var available = output.IsAvailable;
        var started = output.Start(SampleRate, Channels);

        await Assert.That(started).IsEqualTo(available);
    }

    /// <summary>A device enumerator class that Windows does not have finds no default device.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IsAvailableOn_UnknownEnumeratorClass_ReturnsFalse() =>
        await Assert.That(WasapiStreamingAudioOutput.IsAvailableOn(Guid.NewGuid())).IsFalse();

    /// <summary>A write that asks the device for more room than it has fails, so the write gives up.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_DeviceHasLessRoomThanAsked_ReturnsFalse()
    {
        using var output = new WasapiStreamingAudioOutput();
        SkipUnlessAvailable(output);
        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        output.BufferFrames = uint.MaxValue;

        await Assert.That(output.Write(Silence(LongSeconds), CancellationToken.None)).IsFalse();
    }

    /// <summary>Makes silence for a number of seconds of the test stream.</summary>
    /// <param name="seconds">The seconds.</param>
    /// <returns>The samples.</returns>
    private static float[] Silence(double seconds) => new float[(int)(SampleRate * seconds) * Channels];

    /// <summary>Skips the test when the system has no default output device.</summary>
    /// <param name="output">The output.</param>
    private static void SkipUnlessAvailable(WasapiStreamingAudioOutput output)
    {
        if (!output.IsAvailable)
        {
            Skip.Test("This system has no default audio output device.");
        }
    }
}
#endif
