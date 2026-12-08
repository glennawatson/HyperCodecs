// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if MACOS || IOS || TVOS || MACCATALYST
using HyperCodecs.Platform.Audio.Apple;
using HyperCodecs.Platform.Video.VideoToolbox;

namespace HyperCodecs.Tests;

/// <summary>Checks the value types that the Apple audio and video code hands to Core Audio and Core Media, which must hold the numbers the native calls expect.</summary>
public sealed class AppleMediaTypesTests
{
    /// <summary>The sample rate of the test stream.</summary>
    private const int SampleRate = 48_000;

    /// <summary>The number of channels of the stereo test stream.</summary>
    private const int Stereo = 2;

    /// <summary>The value of <c>'lpcm'</c> as a four character code.</summary>
    private const uint LinearPcm = 0x6C70636D;

    /// <summary>The flags of packed float samples.</summary>
    private const uint PackedFloat = 9;

    /// <summary>The bits of a float sample.</summary>
    private const uint FloatBits = 32;

    /// <summary>The bytes of a float sample.</summary>
    private const uint FloatBytes = 4;

    /// <summary>The ticks in a second of a time this decoder writes.</summary>
    private const int TicksPerSecond = 1_000_000;

    /// <summary>The seconds of the test time.</summary>
    private const double Seconds = 2.5;

    /// <summary>Interleaved float stereo and mono descriptions hold the numbers Core Audio needs for linear PCM.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamDescription_FloatAndMonoFloat_DescribePackedFloatPcm()
    {
        var stereo = StreamDescription.Float(SampleRate, Stereo);
        var mono = StreamDescription.MonoFloat(SampleRate);

        await Assert.That(stereo).IsEqualTo(new(SampleRate, LinearPcm, PackedFloat, FloatBytes * Stereo, 1, FloatBytes * Stereo, Stereo, FloatBits, 0));
        await Assert.That(mono).IsEqualTo(new(SampleRate, LinearPcm, PackedFloat, FloatBytes, 1, FloatBytes, 1, FloatBits, 0));
        await Assert.That(StreamDescription.Float(SampleRate, 1)).IsEqualTo(mono);
    }

    /// <summary>A time made from seconds is valid and reads back as the same seconds, and a default time holds no value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CoreMediaTime_FromSecondsAndInvalid_RoundTripOrHoldNothing()
    {
        var time = CoreMediaTime.FromSeconds(Seconds);

        await Assert.That(time.IsValid).IsTrue();
        await Assert.That(time.Scale).IsEqualTo(TicksPerSecond);
        await Assert.That(time.Value).IsEqualTo((long)(Seconds * TicksPerSecond));
        await Assert.That(time.Seconds).IsEqualTo(Seconds);
        await Assert.That(CoreMediaTime.Invalid.IsValid).IsFalse();
        await Assert.That(CoreMediaTime.Invalid.Seconds).IsEqualTo(0);
        await Assert.That(new CoreMediaTime(1, 0, 1, 0).IsValid).IsFalse();
        await Assert.That(new CoreMediaTime(1, 1, 0, 0).IsValid).IsFalse();
    }

    /// <summary>A sample timing keeps the three times it is given in the order Core Media lays them out.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SampleTiming_ThreeTimes_AreKeptInOrder()
    {
        var duration = CoreMediaTime.FromSeconds(1);
        var shown = CoreMediaTime.FromSeconds(Seconds);
        var decoded = CoreMediaTime.Invalid;

        var timing = new SampleTiming(duration, shown, decoded);

        await Assert.That(timing.Duration).IsEqualTo(duration);
        await Assert.That(timing.PresentationTime).IsEqualTo(shown);
        await Assert.That(timing.DecodeTime).IsEqualTo(decoded);
    }
}
#endif
