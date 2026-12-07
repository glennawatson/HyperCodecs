// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Matroska;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests complete elementary streams written by the progressive MPEG video encoder.</summary>
public sealed class MpegVideoIntraEncoderTests
{
    /// <summary>The source width, which clips the final coded macroblock.</summary>
    private const int Width = 31;

    /// <summary>The source height, which clips the final coded macroblock row.</summary>
    private const int Height = 17;

    /// <summary>The first picture's luminance.</summary>
    private const byte EarlyLuminance = 36;

    /// <summary>The second picture's luminance.</summary>
    private const byte LateLuminance = 203;

    /// <summary>The Cb level in both pictures.</summary>
    private const byte BlueDifference = 114;

    /// <summary>The Cr level in both pictures.</summary>
    private const byte RedDifference = 156;

    /// <summary>Encodes two clipped constant pictures, then checks the output dimensions, colour and order.</summary>
    /// <param name="codec">The format used for the progressive sequence.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The sequence and two decoded pictures' sample assertions.</returns>
    /// <exception cref="InvalidDataException">The corresponding container or decoder is unavailable.</exception>
    [Test]
    [Arguments(MediaCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video)]
    public async Task Encode_TwoPictures_PreservesDisplayOrderAndOddDimensions(MediaCodec codec, CancellationToken cancellationToken)
    {
        const int PictureCount = 2;
        const int FramesPerSecond = 25;
        VideoFrame[] frames = [MakeFrame(Width, EarlyLuminance), MakeFrame(Width, LateLuminance)];
        var output = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode(frames, new(codec, MpegVideoFrameRate.Fps25, 1), output, cancellationToken);
        await using var source = new MemoryStream(output.WrittenSpan.ToArray(), false);
        using var container = MediaContainers.Open(source) ?? throw new InvalidDataException("The encoded elementary MPEG video did not open.");
        await Assert.That(container.Tracks[0].Codec).IsEqualTo(codec);
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromSeconds((double)PictureCount / FramesPerSecond));
        var decoded = ReadPictures(container);
        await Assert.That(decoded.Count).IsEqualTo(PictureCount);
        await Assert.That(decoded[0].Width).IsEqualTo(Width);
        await Assert.That(decoded[0].Height).IsEqualTo(Height);
        for (var index = 0; index < frames.Length; index++)
        {
            await Assert.That(decoded[index].Y.AsSpan().SequenceEqual(frames[index].Y)).IsTrue();
            await Assert.That(decoded[index].U.AsSpan().SequenceEqual(frames[index].U)).IsTrue();
            await Assert.That(decoded[index].V.AsSpan().SequenceEqual(frames[index].V)).IsTrue();
            await Assert.That(decoded[index].Time).IsEqualTo((double)index / FramesPerSecond);
        }

        await Assert.That(container.Seek(TimeSpan.FromSeconds(1))).IsTrue();
        var firstPacket = new MediaPacket();
        await Assert.That(container.ReadPacket(firstPacket)).IsTrue();
        await Assert.That(firstPacket.IsKey).IsTrue();
        await Assert.That(firstPacket.Time).IsEqualTo(0.0);
    }

    /// <summary>Checks that a frame layout mismatch leaves the destination unchanged.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The mismatch and output length assertions.</returns>
    [Test]
    public async Task Encode_ChangedDimensions_RejectsBeforeWritingHeader(CancellationToken cancellationToken)
    {
        VideoFrame[] frames = [MakeFrame(Width, EarlyLuminance), MakeFrame(Width + 1, LateLuminance)];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => MpegVideoIntraEncoder.Encode(frames, new(MediaCodec.Mpeg2Video, MpegVideoFrameRate.Fps25, 1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Writes an MPEG video sequence as a Matroska block and decodes it through normal playback.</summary>
    /// <param name="videoCodec">The elementary video codec.</param>
    /// <param name="mapping">Its Matroska mapping.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The decoded samples and track mapping assertions.</returns>
    /// <exception cref="InvalidDataException">The written container or track cannot be opened.</exception>
    [Test]
    [Arguments(MediaCodec.Mpeg1Video, MatroskaVideoCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video, MatroskaVideoCodec.Mpeg2Video)]
    public async Task Encode_MatroskaSequence_DecodesThroughMediaContainers(MediaCodec videoCodec, MatroskaVideoCodec mapping, CancellationToken cancellationToken)
    {
        const int MillisecondsPerFrame = 40;
        var frame = MakeFrame(Width, LateLuminance);
        var picture = new ArrayBufferWriter<byte>();
        MpegVideoIntraEncoder.Encode([frame], new(videoCodec, MpegVideoFrameRate.Fps25, 1), picture, cancellationToken);
        var movie = new ArrayBufferWriter<byte>();
        MatroskaVideoEncoder.Encode(
            new(mapping, Width, Height, default, TimeSpan.FromMilliseconds(MillisecondsPerFrame)),
            [new(picture.WrittenMemory, TimeSpan.Zero, true)],
            movie,
            cancellationToken);
        await using var source = new MemoryStream(movie.WrittenSpan.ToArray(), false);
        using var container = MediaContainers.Open(source) ?? throw new InvalidDataException("The generated Matroska file did not open.");
        var track = container.Tracks[container.FindTrack(MediaTrackKind.Video)];
        await Assert.That(track.Codec).IsEqualTo(videoCodec);
        await Assert.That(track.Configuration.IsEmpty).IsTrue();
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidDataException("The generated Matroska track did not open.");
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        List<VideoFrame> decoded = [];
        decoder.Decode(packet, decoded);
        decoder.Flush(decoded);
        await Assert.That(decoded.Count).IsEqualTo(1);
        await Assert.That(decoded[0].Y.AsSpan().SequenceEqual(frame.Y)).IsTrue();
    }

    /// <summary>Makes a flat picture with different values in each component.</summary>
    /// <param name="width">The source width.</param>
    /// <param name="luminance">The sample in the luminance plane.</param>
    /// <returns>The packed 4:2:0 frame.</returns>
    private static VideoFrame MakeFrame(int width, byte luminance)
    {
        var frame = new VideoFrame(width, Height, 0);
        frame.Y.AsSpan().Fill(luminance);
        frame.U.AsSpan().Fill(BlueDifference);
        frame.V.AsSpan().Fill(RedDifference);
        return frame;
    }

    /// <summary>Feeds an indexed elementary stream into its video decoder.</summary>
    /// <param name="container">The open elementary video stream.</param>
    /// <returns>All decoded frames in display order.</returns>
    /// <exception cref="InvalidDataException">The encoded video track does not have a decoder.</exception>
    private static List<VideoFrame> ReadPictures(MediaContainer container)
    {
        using var decoder = VideoDecoders.Create(container.Tracks[0]) ?? throw new InvalidDataException("The encoded MPEG video track did not open.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];
        while (container.ReadPacket(packet))
        {
            decoder.Decode(packet, frames);
        }

        decoder.Flush(frames);
        return frames;
    }
}
