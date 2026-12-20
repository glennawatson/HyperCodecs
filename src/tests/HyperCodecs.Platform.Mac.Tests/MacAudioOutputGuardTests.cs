// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using HyperCodecs.Platform.Audio.Apple;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks how the Audio Toolbox output takes the streams and buffers CoreAudio refuses.</summary>
public sealed class MacAudioOutputGuardTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels of the test stream.</summary>
    private const int Channels = 2;

    /// <summary>The samples in one buffer of the ring: 25 milliseconds.</summary>
    private const int BufferSamples = SampleRate / 40 * Channels;

    /// <summary>The buffers of a write that is cancelled long before it ends: 20 seconds of sound.</summary>
    private const int LongWriteBuffers = 800;

    /// <summary>More buffers than the ring holds.</summary>
    private const int MoreThanTheRing = 9;

    /// <summary>A stream with no rate and no channels is not opened.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NoFormat_IsNotOpened()
    {
        using var output = new AudioQueueStreamingOutput();

        await Assert.That(AudioQueueStreamingOutput.CanOpen(0, 0)).IsFalse();
        await Assert.That(output.Start(0, 0)).IsFalse();
        await Assert.That(output.Write(new float[BufferSamples], CancellationToken.None)).IsFalse();
    }

    /// <summary>Buffers cannot be made for a queue that does not exist.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AllocateBuffers_NoQueue_GivesAStatus()
    {
        var free = new ConcurrentQueue<nint>();

        await Assert.That(AudioQueueStreamingOutput.AllocateBuffers(0, BufferSamples * sizeof(float), free)).IsNotEqualTo(0);
        await Assert.That(free.IsEmpty).IsTrue();
    }

    /// <summary>With an output device, written sound shows as latency and a cancelled write is dropped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithADevice_ReportsLatencyAndHonoursCancellation()
    {
        using var output = new AudioQueueStreamingOutput();
        if (!output.IsAvailable)
        {
            Skip.Test("This machine has no audio output device.");
        }

        await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
        await Assert.That(output.Write(new float[BufferSamples], new(true))).IsFalse();

        // The write refills the ring for as long as it runs. Sound that was all written before the read could finish playing first.
        using var cancel = new CancellationTokenSource();
        var write = Task.Run(() => output.Write(new float[BufferSamples * LongWriteBuffers], cancel.Token));
        var latency = output.Latency;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1));
        while (latency == TimeSpan.Zero && !write.IsCompleted && await timer.WaitForNextTickAsync())
        {
            latency = output.Latency;
        }

        await cancel.CancelAsync();
        await Assert.That(latency).IsGreaterThan(TimeSpan.Zero);
        await Assert.That(await write).IsFalse();
    }

    /// <summary>With an output device, a buffer that belongs to another queue is refused and the write says so.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WithADevice_AForeignBuffer_FailsTheWrite()
    {
        using var output = new AudioQueueStreamingOutput();
        if (!output.IsAvailable)
        {
            Skip.Test("This machine has no audio output device.");
        }

        var other = OpenQueue();
        try
        {
            var foreign = new ConcurrentQueue<nint>();
            await Assert.That(AudioQueueStreamingOutput.AllocateBuffers(other, BufferSamples * sizeof(float), foreign)).IsEqualTo(0);
            await Assert.That(output.Start(SampleRate, Channels)).IsTrue();
            await Assert.That(foreign.TryDequeue(out var buffer)).IsTrue();

            // Buffers leave the ring in the order they joined it, so the write reaches this one after its own.
            output.Offer(buffer);

            await Assert.That(output.Write(new float[BufferSamples * MoreThanTheRing], CancellationToken.None)).IsFalse();
        }
        finally
        {
            _ = NativeMethods.DisposeQueue(other, 1);
        }
    }

    /// <summary>Opens a second queue.</summary>
    /// <returns>The queue.</returns>
    /// <exception cref="InvalidOperationException">CoreAudio made no queue.</exception>
    private static unsafe nint OpenQueue()
    {
        var format = StreamDescription.Float(SampleRate, Channels);
        nint queue = 0;
        var status = NativeMethods.NewOutputQueue(&format, &Ignore, 0, 0, 0, 0, &queue);
        return status == 0 ? queue : throw new InvalidOperationException($"No queue: {status}.");
    }

    /// <summary>Takes a finished buffer and does nothing with it.</summary>
    /// <param name="userData">Not used.</param>
    /// <param name="queue">The queue.</param>
    /// <param name="buffer">The buffer.</param>
    [UnmanagedCallersOnly]
    private static void Ignore(nint userData, nint queue, nint buffer)
    {
        // The queue is never started, so CoreAudio has nothing to hand back.
    }
}
