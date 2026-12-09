// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests the profiles, rate limits and picture budgets of the MPEG video encoder.</summary>
public sealed partial class MpegVideoIntraEncoderTests
{
    /// <summary>The side of the small pictures.</summary>
    private const int SmallSide = 32;

    /// <summary>The width of a picture that needs the High level.</summary>
    private const int HighWidth = 1_280;

    /// <summary>The height of a picture that needs the High level.</summary>
    private const int HighHeight = 720;

    /// <summary>The width of a full high definition picture.</summary>
    private const int FullWidth = 1_920;

    /// <summary>The height of a full high definition picture.</summary>
    private const int FullHeight = 1_080;

    /// <summary>The width of a standard definition picture.</summary>
    private const int StandardWidth = 720;

    /// <summary>The height of a standard definition picture.</summary>
    private const int StandardHeight = 576;

    /// <summary>The number of pictures that makes the temporal reference wrap.</summary>
    private const int WrappingPictures = 1_025;

    /// <summary>The side of the pictures that wrap the temporal reference.</summary>
    private const int TinySide = 16;

    /// <summary>The range of noise that a picture can have and still fit after the quantizer is raised.</summary>
    private const int ModerateSpread = 40;

    /// <summary>The middle sample value.</summary>
    private const int Neutral = 128;

    /// <summary>The seed of the noise.</summary>
    private const int NoiseSeed = 5;

    /// <summary>A frame rate code that no rate has.</summary>
    private const int UnknownRate = 99;

    /// <summary>A width that no MPEG-2 level allows.</summary>
    private const int TooWide = 1_928;

    /// <summary>The vertical chroma shift of a 4:2:2 picture.</summary>
    private const int NoVerticalShift = 0;

    /// <summary>Checks that a 4:2:2 picture is written and decodes with full height chroma.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FourTwoTwoPicture_DecodesWithFullHeightChroma()
    {
        var frame = Noise(SmallSide, SmallSide, NoVerticalShift, byte.MaxValue);
        var decoded = EncodeAndDecode([frame], MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond25, 1);
        await Assert.That(decoded.Count).IsEqualTo(1);
        await Assert.That(decoded[0].ChromaHeight).IsEqualTo(SmallSide);
        await Assert.That(decoded[0].Y.AsSpan().SequenceEqual(frame.Y)).IsFalse();
    }

    /// <summary>Checks that a picture larger than the Main level is written with a High level profile.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PictureLargerThanMainLevel_DecodesAtItsSize()
    {
        var frame = MakeFrame(HighWidth, HighHeight, LateLuminance);
        var decoded = EncodeAndDecode([frame], MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond25, 1);
        await Assert.That(decoded[0].Width).IsEqualTo(HighWidth);
        await Assert.That(decoded[0].Height).IsEqualTo(HighHeight);
    }

    /// <summary>Checks that pictures and rates that no level allows are refused.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="rate">The frame rate code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TooWide, StandardHeight, (int)MpegVideoFrameRate.FramesPerSecond25)]
    [Arguments(FullWidth, FullHeight, (int)MpegVideoFrameRate.FramesPerSecond60)]
    [Arguments(StandardWidth, StandardHeight, UnknownRate)]
    public async Task Encode_PictureOrRateNoLevelAllows_ThrowsArgumentOutOfRange(int width, int height, int rate)
    {
        var frame = MakeFrame(width, height, LateLuminance);
        await Assert.That(() => MpegVideoIntraEncoder.Encode([frame], new(MediaCodec.Mpeg2Video, (MpegVideoFrameRate)rate, 1), new ArrayBufferWriter<byte>(), CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a codec that is not MPEG video is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CodecThatIsNotMpegVideo_ThrowsArgumentOutOfRange()
    {
        var frame = MakeFrame(Width, Height, LateLuminance);
        await Assert.That(() => MpegVideoIntraEncoder.Encode([frame], new(MediaCodec.H264, MpegVideoFrameRate.FramesPerSecond25, 1), new ArrayBufferWriter<byte>(), CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a sequence of more pictures than the temporal reference counts gets group headers and still decodes in order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MoreThanTheTemporalReferenceCounts_WritesGroupHeaders()
    {
        var frame = MakeFrame(TinySide, TinySide, LateLuminance);
        var frames = Enumerable.Repeat(frame, WrappingPictures).ToArray();
        var decoded = EncodeAndDecode(frames, MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond25, 1);
        await Assert.That(decoded.Count).IsEqualTo(WrappingPictures);
        await Assert.That(decoded[^1].Time).IsGreaterThan(decoded[0].Time);
    }

    /// <summary>Checks that a noisy picture is written with a coarser quantizer when the first try is too big, in both formats.</summary>
    /// <param name="codec">The codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video)]
    public async Task Encode_NoisyPicture_DecodesAtItsSize(MediaCodec codec)
    {
        var frame = Noise(StandardWidth, StandardHeight, 1, codec == MediaCodec.Mpeg1Video ? byte.MaxValue : ModerateSpread);
        var decoded = EncodeAndDecode([frame], codec, MpegVideoFrameRate.FramesPerSecond25, 1);
        await Assert.That(decoded[0].Width).IsEqualTo(StandardWidth);
    }

    /// <summary>Checks that a picture that cannot fit its buffer at the coarsest quantizer is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PictureTooBigForItsBuffer_ThrowsInvalidData()
    {
        var frame = Noise(FullWidth, FullHeight, 1, byte.MaxValue);
        await Assert.That(() => MpegVideoIntraEncoder.Encode([frame], new(MediaCodec.Mpeg2Video, MpegVideoFrameRate.FramesPerSecond24, 1), new ArrayBufferWriter<byte>(), CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>Encodes pictures and decodes them again.</summary>
    /// <param name="frames">The pictures.</param>
    /// <param name="codec">The codec.</param>
    /// <param name="rate">The frame rate.</param>
    /// <param name="quantizer">The starting quantizer.</param>
    /// <returns>The decoded pictures.</returns>
    /// <exception cref="InvalidDataException">The stream did not open.</exception>
    private static List<VideoFrame> EncodeAndDecode(VideoFrame[] frames, MediaCodec codec, MpegVideoFrameRate rate, int quantizer)
    {
        var output = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode(frames, new(codec, rate, quantizer), output, CancellationToken.None);
        using var source = new MemoryStream(output.WrittenSpan.ToArray(), false);
        using var container = MediaContainers.Open(source) ?? throw new InvalidDataException("The encoded stream did not open.");
        return ReadPictures(container);
    }

    /// <summary>Makes a flat picture of a size.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="luminance">The luma value.</param>
    /// <returns>The picture.</returns>
    private static VideoFrame MakeFrame(int width, int height, byte luminance)
    {
        var frame = new VideoFrame(width, height, 0);
        frame.Y.AsSpan().Fill(luminance);
        frame.U.AsSpan().Fill(BlueDifference);
        frame.V.AsSpan().Fill(RedDifference);
        return frame;
    }

    /// <summary>Makes a picture of random samples.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="verticalShift">The vertical chroma shift.</param>
    /// <param name="spread">The range of the noise around the middle value.</param>
    /// <returns>The picture.</returns>
    private static VideoFrame Noise(int width, int height, int verticalShift, int spread)
    {
        var frame = new VideoFrame(width, height, 0, 1, verticalShift, VideoFrame.ByteSampleBits);
        var random = new SeededRandom(NoiseSeed);
        foreach (var plane in new[] { frame.Y, frame.U, frame.V })
        {
            for (var index = 0; index < plane.Length; index++)
            {
                plane[index] = (byte)(Neutral - (spread >> 1) + random.Next(spread));
            }
        }

        return frame;
    }
}
