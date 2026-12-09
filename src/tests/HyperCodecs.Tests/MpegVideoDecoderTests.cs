// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests MPEG pictures and their presentation order at the public video decoder entry point.</summary>
public sealed partial class MpegVideoDecoderTests
{
    /// <summary>The width and height of one 4:2:0 macroblock.</summary>
    private const int Side = 16;

    /// <summary>The width and height of each chroma plane.</summary>
    private const int ChromaSide = 8;

    /// <summary>The initial luma DC step moves the samples one level above neutral.</summary>
    private const byte Luma = 129;

    /// <summary>Both chroma blocks have an unchanged DC predictor.</summary>
    private const byte Chroma = 128;

    /// <summary>The packet time, in seconds.</summary>
    private const double Time = 0.25;

    /// <summary>The failure when the factory cannot open the MPEG-1 test track.</summary>
    private const string Mpeg1Unavailable = "The MPEG-1 video decoder is unavailable.";

    /// <summary>Gets a 16 by 16 square-sample sequence with default quantizers.</summary>
    private static ReadOnlySpan<byte> Sequence => [0x00, 0x00, 0x01, 0xB3, 0x01, 0x00, 0x10, 0x13, 0x00, 0x00, 0x60, 0xA0];

    /// <summary>Gets the sequence extension for progressive MPEG-2 4:2:0.</summary>
    private static ReadOnlySpan<byte> SequenceExtension => [0x00, 0x00, 0x01, 0xB5, 0x14, 0x8A, 0x00, 0x01, 0x00, 0x00];

    /// <summary>Gets a picture header for an intra picture.</summary>
    private static ReadOnlySpan<byte> Picture => [0x00, 0x00, 0x01, 0x00, 0x00, 0x0F, 0xFF, 0xF8];

    /// <summary>Gets the MPEG-2 extension for a progressive frame picture with the default coefficient code table.</summary>
    private static ReadOnlySpan<byte> PictureExtension => [0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF3, 0x41, 0x80];

    /// <summary>Gets a slice with one macroblock, luminance DC differential of one, and no AC coefficients.</summary>
    private static ReadOnlySpan<byte> Slice => [0x00, 0x00, 0x01, 0x01, 0x0B, 0x34, 0xA5, 0x22, 0x20];

    /// <summary>Gets a P macroblock with zero motion and a positive residual for the first luma block.</summary>
    private static ReadOnlySpan<byte> ForwardSlice => [0x00, 0x00, 0x01, 0x01, 0x13, 0xEA, 0x80];

    /// <summary>Gets a B macroblock with two zero motion vectors and no residual.</summary>
    private static ReadOnlySpan<byte> BidirectionalSlice => [0x00, 0x00, 0x01, 0x01, 0x0B, 0x78];

    /// <summary>Gets a D-picture with only DC coefficients followed by a macroblock end bit.</summary>
    private static ReadOnlySpan<byte> ConstantCoefficientPicture =>
    [0x00, 0x00, 0x01, 0x00, 0x00, 0x27, 0xFF, 0xF8, 0x00, 0x00, 0x01, 0x01, 0x0B, 0x32, 0x40, 0x80];

    /// <summary>Checks both MPEG variants with sequence information placed outside the picture packet.</summary>
    /// <param name="codec">The decoder to create.</param>
    /// <returns>The frame dimensions, samples and timestamp checks.</returns>
    /// <exception cref="InvalidOperationException">The factory does not create the decoder.</exception>
    [Test]
    [Arguments(MediaCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video)]
    public async Task Decode_ConfiguredIntraPicture_PreservesNativePlanes(MediaCodec codec)
    {
        var configuration = codec == MediaCodec.Mpeg2Video ? Sequence.ToArray().Concat(SequenceExtension.ToArray()).ToArray() : Sequence.ToArray();
        var track = new MediaTrack(0, MediaTrackKind.Video, codec, 0, 0, 0, Side, Side, configuration);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("The MPEG video decoder is unavailable.");
        decoder.Reset();
        List<VideoFrame> output = [];
        decoder.Decode(CreatePicture(codec), output);
        decoder.Flush(output);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(1);
        await Assert.That(output.Count).IsEqualTo(1);
        var frame = output[0];
        await Assert.That(frame.Time).IsEqualTo(Time);
        await Assert.That(frame.ChromaWidth).IsEqualTo(ChromaSide);
        await Assert.That(frame.ChromaHeight).IsEqualTo(ChromaSide);
        await Assert.That(frame.Y.AsSpan().ContainsAnyExcept(Luma)).IsFalse();
        await Assert.That(frame.U.AsSpan().ContainsAnyExcept(Chroma)).IsFalse();
        await Assert.That(frame.V.AsSpan().ContainsAnyExcept(Chroma)).IsFalse();
    }

    /// <summary>Checks that a short slice does not leave either a frame or a newly parsed sequence active.</summary>
    /// <returns>The exception, atomicity and retry assertions.</returns>
    /// <exception cref="InvalidOperationException">The MPEG-1 decoder is unavailable.</exception>
    [Test]
    public async Task Decode_IncompleteSlice_DoesNotCommitFrameOrSequence()
    {
        const MediaCodec Codec = MediaCodec.Mpeg1Video;
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, Codec, 0, 0, 0, Side, Side, default))
            ?? throw new InvalidOperationException(Mpeg1Unavailable);
        var truncated = CreatePicture(Codec, Sequence, Slice[..^1]);
        List<VideoFrame> output = [];
        await Assert.That(() => decoder.Decode(truncated, output)).Throws<InvalidDataException>();
        var notConfigured = CreatePicture(Codec);
        await Assert.That(() => decoder.Decode(notConfigured, output)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
        decoder.Decode(CreatePicture(Codec, Sequence, Slice), output);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Y.AsSpan().ContainsAnyExcept(Luma)).IsFalse();
    }

    /// <summary>Decodes I, P, B packets and checks that both references and the B-picture arrive in presentation order.</summary>
    /// <returns>The output order, predicted samples and residual assertions.</returns>
    /// <exception cref="InvalidOperationException">The MPEG-1 video decoder is unavailable.</exception>
    [Test]
    public async Task Decode_ForwardAndBidirectionalPictures_PreservesDisplayOrderAndPrediction()
    {
        const int ForwardTime = 2;
        const int ForwardType = 2;
        const int BidirectionalType = 3;
        const int PictureCount = 3;
        const int PicturesBeforeFlush = PictureCount - 1;
        const byte ReconstructedLuma = Luma + 1;
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Mpeg1Video, 0, 0, 0, Side, Side, Sequence.ToArray()))
            ?? throw new InvalidOperationException(Mpeg1Unavailable);
        List<VideoFrame> output = [];
        decoder.Decode(CreatePicture(MediaCodec.Mpeg1Video), output);
        await Assert.That(output.Count).IsEqualTo(0);
        decoder.Decode(CreatePredictedPicture(ForwardTime, ForwardType, ForwardSlice), output);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Time).IsEqualTo(Time);
        decoder.Decode(CreatePredictedPicture(1, BidirectionalType, BidirectionalSlice), output);
        await Assert.That(output.Count).IsEqualTo(PicturesBeforeFlush);
        await Assert.That(output[1].Time).IsEqualTo(1.0);
        await Assert.That(output[1].Y[0]).IsEqualTo(ReconstructedLuma);
        await Assert.That(output[1].Y[ChromaSide]).IsEqualTo(Luma);
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(PictureCount);
        await Assert.That(output[^1].Time).IsEqualTo((double)ForwardTime);
        await Assert.That(output[^1].Y[0]).IsEqualTo(ReconstructedLuma);
        await Assert.That(output[^1].U[0]).IsEqualTo(Chroma);
    }

    /// <summary>Checks D-picture syntax without AC codes and rejects a missing macroblock end bit.</summary>
    /// <returns>The end marker, DC predictor and immediate output assertions.</returns>
    /// <exception cref="InvalidOperationException">The MPEG-1 video decoder is unavailable.</exception>
    [Test]
    public async Task Decode_ConstantCoefficientPicture_RequiresMacroblockEndBit()
    {
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Mpeg1Video, 0, 0, 0, Side, Side, Sequence.ToArray()))
            ?? throw new InvalidOperationException(Mpeg1Unavailable);
        var packet = new MediaPacket();
        ConstantCoefficientPicture[..^1].CopyTo(packet.Begin(0, ConstantCoefficientPicture.Length - 1, Time, 0, true));
        List<VideoFrame> output = [];
        await Assert.That(() => decoder.Decode(packet, output)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
        ConstantCoefficientPicture.CopyTo(packet.Begin(0, ConstantCoefficientPicture.Length, Time, 0, true));
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Y.AsSpan().ContainsAnyExcept(Luma)).IsFalse();
        await Assert.That(output[0].U.AsSpan().ContainsAnyExcept(Chroma)).IsFalse();
        await Assert.That(output[0].V.AsSpan().ContainsAnyExcept(Chroma)).IsFalse();
    }

    /// <summary>Creates one picture packet with the full slice and no sequence header.</summary>
    /// <param name="codec">Whether to include the MPEG-2 picture extension.</param>
    /// <returns>The packet at the test timestamp.</returns>
    private static MediaPacket CreatePicture(MediaCodec codec) => CreatePicture(codec, [], Slice);

    /// <summary>Creates one picture packet with the supplied sequence and slice bytes.</summary>
    /// <param name="codec">Whether to include the MPEG-2 picture extension.</param>
    /// <param name="sequence">Any sequence bytes preceding the picture.</param>
    /// <param name="slice">The slice, which may be truncated.</param>
    /// <returns>The packet at the test timestamp.</returns>
    private static MediaPacket CreatePicture(MediaCodec codec, ReadOnlySpan<byte> sequence, ReadOnlySpan<byte> slice)
    {
        var extension = codec == MediaCodec.Mpeg2Video ? PictureExtension : [];
        var packet = new MediaPacket();
        var destination = packet.Begin(0, sequence.Length + Picture.Length + extension.Length + slice.Length, Time, 0, true);
        sequence.CopyTo(destination);
        destination = destination[sequence.Length..];
        Picture.CopyTo(destination);
        destination = destination[Picture.Length..];
        extension.CopyTo(destination);
        slice.CopyTo(destination[extension.Length..]);
        return packet;
    }

    /// <summary>Writes a small MPEG-1 predicted-picture header before the supplied slice.</summary>
    /// <param name="time">The temporal reference and test timestamp.</param>
    /// <param name="type">The MPEG picture coding type.</param>
    /// <param name="slice">The matching coded macroblock.</param>
    /// <returns>The picture packet.</returns>
    private static MediaPacket CreatePredictedPicture(int time, int type, ReadOnlySpan<byte> slice)
    {
        const int TemporalBits = 10;
        const int TypeBits = 3;
        const int DelayBits = 16;
        const int MotionBits = 4;
        const int BidirectionalType = 3;
        const int StartBytes = sizeof(uint);
        const int PictureHeaderBytes = 5;
        var packet = new MediaPacket();
        var destination = packet.Begin(0, StartBytes + PictureHeaderBytes + slice.Length, time, 0, false);
        ReadOnlySpan<byte> start = [0, 0, 1, 0];
        start.CopyTo(destination);
        var bits = new Bits.MostSignificantBitWriter(destination.Slice(StartBytes, PictureHeaderBytes));
        bits.Write((uint)time, TemporalBits);
        bits.Write((uint)type, TypeBits);
        bits.Write(ushort.MaxValue, DelayBits);
        bits.Write(1, MotionBits);
        if (type == BidirectionalType)
        {
            bits.Write(1, MotionBits);
        }

        bits.Write(0, 1);
        _ = bits.Complete();
        slice.CopyTo(destination[(StartBytes + PictureHeaderBytes)..]);
        return packet;
    }
}
