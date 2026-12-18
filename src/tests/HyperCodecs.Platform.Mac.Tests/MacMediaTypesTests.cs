// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using CsCheck;
using HyperCodecs.Platform.Audio.Apple;
using HyperCodecs.Platform.Video.VideoToolbox;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks the values handed to Core Audio and Core Media, which must be laid out as Apple's headers have them.</summary>
public sealed class MacMediaTypesTests
{
    /// <summary>The bytes of an <c>AudioStreamBasicDescription</c>.</summary>
    private const int StreamDescriptionBytes = 40;

    /// <summary>The bytes of a <c>CMTime</c>.</summary>
    private const int TimeBytes = 24;

    /// <summary>The bytes of a <c>CMSampleTimingInfo</c>.</summary>
    private const int TimingBytes = 72;

    /// <summary>The fastest sample rate tried.</summary>
    private const int FastestRate = 384_000;

    /// <summary>The most channels tried.</summary>
    private const int MostChannels = 32;

    /// <summary>The longest time tried, in microseconds.</summary>
    private const long LongestMicroseconds = 1_000_000_000_000;

    /// <summary>The ticks in a second of a time the decoder writes.</summary>
    private const double TicksPerSecond = 1_000_000;

    /// <summary>The structures are as long as the native ones.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Structures_AreAsLongAsTheNativeOnes()
    {
        await Assert.That(Unsafe.SizeOf<StreamDescription>()).IsEqualTo(StreamDescriptionBytes);
        await Assert.That(Unsafe.SizeOf<CoreMediaTime>()).IsEqualTo(TimeBytes);
        await Assert.That(Unsafe.SizeOf<SampleTiming>()).IsEqualTo(TimingBytes);
    }

    /// <summary>Any rate and channel count describes one frame of interleaved floats in each packet.</summary>
    [Test]
    public void StreamDescription_AnyStream_HoldsOneFrameInEachPacket() =>
        Gen.Select(Gen.Int[1, FastestRate], Gen.Int[1, MostChannels])
            .Sample(static (rate, channels) =>
            {
                var description = StreamDescription.Float(rate, channels);
                return (int)description.SampleRate == rate && description.ChannelsPerFrame == channels && description.FramesPerPacket == 1
                    && description.BytesPerFrame == sizeof(float) * channels && description.BytesPerPacket == description.BytesPerFrame;
            });

    /// <summary>A time without the valid flag, or without a scale, holds no value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CoreMediaTime_Unusable_HoldsNothing()
    {
        await Assert.That(CoreMediaTime.Invalid.IsValid).IsFalse();
        await Assert.That(CoreMediaTime.Invalid.Seconds).IsEqualTo(0);
        await Assert.That(new CoreMediaTime(1, 0, 1, 0).IsValid).IsFalse();
        await Assert.That(new CoreMediaTime(1, 1, 0, 0).IsValid).IsFalse();
    }

    /// <summary>Any time the decoder writes reads back as the same seconds.</summary>
    [Test]
    public void CoreMediaTime_AnyMicrosecond_ReadsBack() =>
        Gen.Long[-LongestMicroseconds, LongestMicroseconds]
            .Sample(static ticks => CoreMediaTime.FromSeconds(ticks / TicksPerSecond) is { IsValid: true } time && time.Value == ticks);
}
