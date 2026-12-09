// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Audio.Linux;

namespace HyperCodecs.Tests;

/// <summary>Checks the PulseAudio output: the calls that need no sound server always, and the calls that play silence when a sound server answers.</summary>
public sealed class PulseStreamingAudioOutputTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The channels of the test stream.</summary>
    private const int Channels = 2;

    /// <summary>The seconds of silence the tests play.</summary>
    private const double Seconds = 0.1;

    /// <summary>A library name no system has.</summary>
    private const string MissingLibrary = "libhypercodecs-missing.so.0";

    /// <summary>The latency the test sound server reports, in microseconds.</summary>
    private const ulong ReportedMicroseconds = 200_000;

    /// <summary>The microseconds in a second.</summary>
    private const double MicrosecondsPerSecond = 1_000_000;

    /// <summary>The samples of one frame short of a whole number of frames.</summary>
    private const int PartialFrameSamples = 3;

    /// <summary>The format and size values of the sample specification the tests compare.</summary>
    private const int Format = 5;

    /// <summary>The channel count of the other specification.</summary>
    private const byte OtherChannels = 6;

    /// <summary>Whether the library that holds PulseAudio's simple API loads is the same as whether the output says it is available.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IsAvailable_LibraryLoads_MatchesTheNativeLibrary()
    {
        SkipUnlessLinux();
        using var output = new PulseStreamingAudioOutput();

        await Assert.That(output.IsAvailable).IsEqualTo(NativeMethods.LibraryLoads());
        await Assert.That(NativeMethods.LibraryLoads(MissingLibrary)).IsFalse();
    }

    /// <summary>An output whose client library is not installed is not available and does not start.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Start_LibraryMissing_ReturnsFalse()
    {
        SkipUnlessLinux();
        using var output = new PulseStreamingAudioOutput(MissingLibrary);

        await Assert.That(output.IsAvailable).IsFalse();
        await Assert.That(output.Start(SampleRate, Channels)).IsFalse();
    }

    /// <summary>A latency the sound server reports is counted down by the clock, and the value it gives on error is ignored.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Record_ReportedLatency_IsCountedDownAndErrorIsIgnored()
    {
        SkipUnlessLinux();
        using var output = new PulseStreamingAudioOutput();

        output.Record(ulong.MaxValue);
        var afterError = output.Latency;
        output.Record(ReportedMicroseconds);
        var afterReport = output.Latency;

        await Assert.That(afterError).IsEqualTo(TimeSpan.Zero);
        await Assert.That(afterReport).IsGreaterThan(TimeSpan.Zero);
        await Assert.That(afterReport).IsLessThanOrEqualTo(TimeSpan.FromSeconds((double)ReportedMicroseconds / MicrosecondsPerSecond));
    }

    /// <summary>An output that was never started reports no latency and refuses sound.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_NeverStarted_ReturnsFalse()
    {
        SkipUnlessLinux();
        using var output = new PulseStreamingAudioOutput();
        var samples = Silence();

        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(samples, CancellationToken.None)).IsFalse();
        output.Flush();
        output.Close();
    }

    /// <summary>A stream with no channels is refused by the sound server.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Start_NoChannels_ReturnsFalse()
    {
        SkipUnlessLinux();
        using var output = new PulseStreamingAudioOutput();

        await Assert.That(output.Start(SampleRate, 0)).IsFalse();
        await Assert.That(output.Write(Silence(), CancellationToken.None)).IsFalse();
    }

    /// <summary>A started stream takes sound, reports a latency, can be flushed and closed, and refuses sound once closed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_StartedStream_PlaysAndCloses()
    {
        using var output = StartedOrSkip();
        var samples = Silence();

        var written = output.Write(samples, CancellationToken.None);
        var latency = output.Latency;
        output.Flush();
        output.Close();
        output.Close();

        await Assert.That(written).IsTrue();
        await Assert.That(latency).IsGreaterThanOrEqualTo(TimeSpan.Zero);
        await Assert.That(output.Latency).IsEqualTo(TimeSpan.Zero);
        await Assert.That(output.Write(samples, CancellationToken.None)).IsFalse();
        output.Flush();
    }

    /// <summary>Starting a started output again replaces the stream.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Start_AlreadyStarted_ReplacesTheStream()
    {
        using var output = StartedOrSkip();

        var started = output.Start(SampleRate, Channels);

        await Assert.That(started).IsTrue();
        await Assert.That(output.Write(Silence(), CancellationToken.None)).IsTrue();
    }

    /// <summary>A write that is cancelled before it starts plays nothing and returns false.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_CancelledToken_ReturnsFalse()
    {
        using var output = StartedOrSkip();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.That(output.Write(Silence(), source.Token)).IsFalse();
    }

    /// <summary>Sound that is not a whole number of frames is refused by the sound server, and the write reports it.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Write_PartialFrame_ReturnsFalse()
    {
        using var output = StartedOrSkip();
        var samples = new float[PartialFrameSamples];

        await Assert.That(output.Write(samples, CancellationToken.None)).IsFalse();
    }

    /// <summary>Sample specifications compare by their format, rate and channels.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Equals_SampleSpecifications_CompareByValue()
    {
        PulseSampleSpecification specification = new(Format, SampleRate, Channels);
        PulseSampleSpecification same = new(Format, SampleRate, Channels);
        PulseSampleSpecification other = new(Format, SampleRate, OtherChannels);
        PulseSampleSpecification otherRate = new(Format, SampleRate + 1, Channels);
        PulseSampleSpecification otherFormat = new(Format + 1, SampleRate, Channels);

        await Assert.That(specification == same).IsTrue();
        await Assert.That(specification != other).IsTrue();
        await Assert.That(specification.Equals((object)same)).IsTrue();
        await Assert.That(specification.Equals((object?)null)).IsFalse();
        await Assert.That(specification.Equals(other)).IsFalse();
        await Assert.That(specification.Equals(otherRate)).IsFalse();
        await Assert.That(specification.Equals(otherFormat)).IsFalse();
        await Assert.That(specification.Equals(new object())).IsFalse();
        await Assert.That(specification.GetHashCode()).IsEqualTo(same.GetHashCode());
    }

    /// <summary>Makes the samples of a short stretch of silence.</summary>
    /// <returns>The samples.</returns>
    private static float[] Silence() => new float[(int)(SampleRate * Seconds) * Channels];

    /// <summary>Starts an output on the sound server, or skips the test when no sound server answers.</summary>
    /// <returns>The started output.</returns>
    private static PulseStreamingAudioOutput StartedOrSkip()
    {
        SkipUnlessLinux();
        var output = new PulseStreamingAudioOutput();
        if (!output.Start(SampleRate, Channels))
        {
            output.Dispose();
            Skip.Test("No PulseAudio server answers on this machine.");
        }

        return output;
    }

    /// <summary>Skips the test when the system is not Linux, where PulseAudio is used.</summary>
    private static void SkipUnlessLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("PulseAudio is only used on Linux.");
        }
    }
}
