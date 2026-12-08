// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video;

namespace HyperCodecs.Tests;

/// <summary>Checks how the system decoder factory chooses between the operating system's decoders and the C# decoders, on every platform.</summary>
public sealed class PlatformVideoDecodersTests
{
    /// <summary>The width of the smallest picture the system decoders are used for.</summary>
    private const int MinimumWidth = 640;

    /// <summary>The height of the smallest picture the system decoders are used for.</summary>
    private const int MinimumHeight = 360;

    /// <summary>The width that makes a picture large enough for the system decoders.</summary>
    private const int LargeWidth = 1920;

    /// <summary>The height that makes a picture large enough for the system decoders.</summary>
    private const int LargeHeight = 1080;

    /// <summary>The H.264 fixture whose coding system decoders commonly do not take.</summary>
    private const string TenBitFile = "h264-10bit-420-cabac.mp4";

    /// <summary>The channels of the sound track.</summary>
    private const int Channels = 2;

    /// <summary>The sample rate of the sound track.</summary>
    private const int SampleRate = 48_000;

    /// <summary>A null track throws ArgumentNullException.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_NullTrack_Throws() =>
        await Assert.That(static () => PlatformVideoDecoders.Create(TestArguments.Null<MediaTrack>())).Throws<ArgumentNullException>();

    /// <summary>A picture is large enough from 640 by 360 pixels, which is counted in pixels and not by either side.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IsLargeEnough_AroundTheBoundary_CountsPixels()
    {
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File);

        await Assert.That(PlatformVideoDecoders.IsLargeEnough(track with { Width = MinimumWidth, Height = MinimumHeight })).IsTrue();
        await Assert.That(PlatformVideoDecoders.IsLargeEnough(track with { Width = MinimumWidth - 1, Height = MinimumHeight })).IsFalse();
        await Assert.That(PlatformVideoDecoders.IsLargeEnough(track with { Width = MinimumHeight, Height = MinimumWidth })).IsTrue();
        await Assert.That(PlatformVideoDecoders.IsLargeEnough(track with { Width = int.MaxValue, Height = int.MaxValue })).IsTrue();
    }

    /// <summary>A track the operating system cannot decode gives no decoder and a reason.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreateNative_SoundTrack_GivesNoDecoderAndAReason()
    {
        var track = SoundTrack();

        using var decoder = PlatformVideoDecoders.TryCreateNative(track, out var reason);

        await Assert.That(decoder).IsNull();
        await Assert.That(reason).IsNotNull();
    }

    /// <summary>A track no decoder reads gives no decoder, large or small.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_TrackNoDecoderReads_GivesNull()
    {
        var small = SoundTrack();

        await Assert.That(PlatformVideoDecoders.Create(small)).IsNull();
        await Assert.That(PlatformVideoDecoders.Create(small with { Width = LargeWidth, Height = LargeHeight })).IsNull();
    }

    /// <summary>A track a C# decoder reads always gets a decoder, whether the picture is small or large and whether or not the system decoder takes it.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(VaTestStreams.H264File)]
    [Arguments(TenBitFile)]
    [Arguments(VaTestStreams.H265File)]
    public async Task Create_TrackACSharpDecoderReads_GivesADecoder(string file)
    {
        var small = VaTestStreams.VideoTrack(file);
        var large = small with { Width = LargeWidth, Height = LargeHeight };

        using var smallDecoder = PlatformVideoDecoders.Create(small);
        using var largeDecoder = PlatformVideoDecoders.Create(large);

        await Assert.That(smallDecoder).IsNotNull();
        await Assert.That(largeDecoder).IsNotNull();
    }

    /// <summary>Makes a sound track, which no video decoder reads.</summary>
    /// <returns>The track.</returns>
    private static MediaTrack SoundTrack() => new(0, MediaTrackKind.Audio, MediaCodec.Pcm, SampleRate, Channels, Channels, 0, 0, ReadOnlyMemory<byte>.Empty);
}
