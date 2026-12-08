// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex P prediction against the standard's separate filter equations.</summary>
public sealed class H263ResamplingTests
{
    /// <summary>The small custom size used for the factor-of-four tests.</summary>
    private const int SmallSide = 16;

    /// <summary>The doubled custom picture size.</summary>
    private const int LargeSide = SmallSide + SmallSide;

    /// <summary>The test picture quantizer.</summary>
    private const int Quantizer = 3;

    /// <summary>The reported failure if a test decoder cannot be opened.</summary>
    private const string DecoderError = "The H.263 resampling decoder was not selected.";

    /// <summary>Checks that the encoder and elementary index preserve a predictively coded picture size change.</summary>
    /// <param name="cancellationToken">Cancels encoding both pictures.</param>
    /// <returns>The header, reconstruction and seek checks.</returns>
    /// <exception cref="InvalidOperationException">The expected stream or decoder could not be opened.</exception>
    [Test]
    public async Task EncodeResampled_DoubledSize_UsesAnnexPFilter(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(SmallSide, SmallSide, Quantizer, H263MotionMode.ExtendedBounded);
        var sequence = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(CreateGradient(SmallSide), false, sequence, cancellationToken);
        using var initial = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, SmallSide, SmallSide, default))
            ?? throw new InvalidOperationException(DecoderError);
        var independent = Decode(initial, sequence.WrittenSpan, intra: true);
        var expected = new VideoFrame(LargeSide, LargeSide, 0);
        DoublePlane(independent.Y, SmallSide, expected.Y);
        DoublePlane(independent.U, independent.ChromaWidth, expected.U);
        DoublePlane(independent.V, independent.ChromaWidth, expected.V);
        encoder.EncodeResampled(expected, sequence, cancellationToken);

        await using var input = new MemoryStream(sequence.WrittenMemory.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The resampled elementary stream did not open.");
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException(DecoderError);
        var packet = new MediaPacket();
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        _ = Decode(decoder, packet.Data, intra: true);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsFalse();
        await Assert.That(ContainsOnlySkips(packet.Data, cancellationToken)).IsTrue();
        var result = Decode(decoder, packet.Data, intra: false);
        await Assert.That(result.Width).IsEqualTo(LargeSide);
        await Assert.That(result.Height).IsEqualTo(LargeSide);
        await Assert.That(result.Y.AsSpan().SequenceEqual(expected.Y)).IsTrue();
        await Assert.That(result.U.AsSpan().SequenceEqual(expected.U)).IsTrue();
        await Assert.That(result.V.AsSpan().SequenceEqual(expected.V)).IsTrue();
    }

    /// <summary>Checks that a change in size does not discard recycled pictures of the other size.</summary>
    /// <param name="cancellationToken">Cancels writing the alternating pictures.</param>
    /// <returns>The picture reuse checks.</returns>
    /// <exception cref="InvalidOperationException">The decoder could not be opened.</exception>
    [Test]
    public async Task DecodeResampled_AlternatingSizes_ReusesBothRecycledPictures(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(SmallSide, SmallSide, Quantizer, H263MotionMode.ExtendedBounded);
        var smaller = CreateGradient(SmallSide);
        var larger = CreateGradient(LargeSide);
        var output = new ArrayBufferWriter<byte>();
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, SmallSide, SmallSide, default))
            ?? throw new InvalidOperationException(DecoderError);
        _ = encoder.Encode(smaller, false, output, cancellationToken);
        var smallPicture = Decode(decoder, output.WrittenSpan, intra: true);
        decoder.Recycle(smallPicture);
        var largePicture = EncodeAndDecodeResized(encoder, decoder, larger, output, cancellationToken);
        decoder.Recycle(largePicture);

        var smallAgain = EncodeAndDecodeResized(encoder, decoder, smaller, output, cancellationToken);
        var largeAgain = EncodeAndDecodeResized(encoder, decoder, larger, output, cancellationToken);
        await Assert.That(ReferenceEquals(smallPicture, smallAgain)).IsTrue();
        await Assert.That(ReferenceEquals(largePicture, largeAgain)).IsTrue();
    }

    /// <summary>Checks that a skip-only picture preserves the explicit warp and its custom fill.</summary>
    /// <param name="cancellationToken">Cancels writing or reading the pictures.</param>
    /// <returns>The warp, skip flags, and reconstructed samples.</returns>
    /// <exception cref="InvalidOperationException">The decoder could not be opened.</exception>
    [Test]
    public async Task EncodeResampled_ExplicitWarpMatchingInput_WritesOnlySkips(CancellationToken cancellationToken)
    {
        const int PartialSide = SmallSide + H263Format.CustomUnit;
        const int MaximumDisplacement = 4_095;
        const byte FillLuma = 27;
        const byte FillBlueDifference = 89;
        const byte FillRedDifference = 147;
        var fill = new H263WarpColor(FillLuma, FillBlueDifference, FillRedDifference);
        var outside = new H263WarpOffset(MaximumDisplacement, MaximumDisplacement);
        var warp = new H263ReferenceWarp(outside, outside, outside, outside, H263WarpPrecision.SixteenthPixel, H263WarpFill.Color, fill);
        var encoder = new H263Encoder(SmallSide, SmallSide, Quantizer, H263MotionMode.ExtendedBounded);
        var output = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(CreateGradient(SmallSide), false, output, cancellationToken);
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, SmallSide, SmallSide, default))
            ?? throw new InvalidOperationException(DecoderError);
        _ = Decode(decoder, output.WrittenSpan, intra: true);
        var expected = new VideoFrame(PartialSide, PartialSide, 0);
        expected.Y.AsSpan().Fill(fill.Luma);
        expected.U.AsSpan().Fill(fill.BlueDifference);
        expected.V.AsSpan().Fill(fill.RedDifference);
        output.ResetWrittenCount();
        encoder.EncodeResampled(expected, warp, output, cancellationToken);

        await Assert.That(ContainsOnlySkips(output.WrittenSpan, cancellationToken)).IsTrue();
        var result = Decode(decoder, output.WrittenSpan, intra: false);
        await Assert.That(result.Y.AsSpan().SequenceEqual(expected.Y)).IsTrue();
        await Assert.That(result.U.AsSpan().SequenceEqual(expected.U)).IsTrue();
        await Assert.That(result.V.AsSpan().SequenceEqual(expected.V)).IsTrue();
    }

    /// <summary>Checks the declared fill mode at a translated picture's lower-right sample.</summary>
    /// <param name="fill">The fill mode being tested.</param>
    /// <param name="cancellationToken">Cancels writing the reference.</param>
    /// <returns>The expected luma and chroma samples.</returns>
    /// <exception cref="InvalidOperationException">The decoder could not be opened.</exception>
    [Test]
    [Arguments(H263WarpFill.Clip)]
    [Arguments(H263WarpFill.Black)]
    [Arguments(H263WarpFill.Gray)]
    [Arguments(H263WarpFill.Color)]
    public async Task Decode_ExplicitWarp_UsesDeclaredFill(H263WarpFill fill, CancellationToken cancellationToken)
    {
        const byte Luma = 40;
        const byte BlueDifference = 80;
        const byte RedDifference = 170;
        const byte FillLuma = 17;
        const byte FillBlue = 97;
        const byte FillRed = 35;
        const byte Black = 16;
        const byte Neutral = 128;
        var reference = new VideoFrame(SmallSide, SmallSide, 0);
        reference.Y.AsSpan().Fill(Luma);
        reference.U.AsSpan().Fill(BlueDifference);
        reference.V.AsSpan().Fill(RedDifference);
        var encoder = new H263Encoder(SmallSide, SmallSide, Quantizer, H263MotionMode.ExtendedBounded);
        var file = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(reference, false, file, cancellationToken);
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, SmallSide, SmallSide, default))
            ?? throw new InvalidOperationException(DecoderError);
        _ = Decode(decoder, file.WrittenSpan, intra: true);
        var warp = new H263ReferenceWarp(new(1, 1), default, default, default, H263WarpPrecision.SixteenthPixel, fill, new(FillLuma, FillBlue, FillRed));
        var result = Decode(decoder, CreateWarpedSkip(warp), intra: false);

        var border = fill switch
        {
            H263WarpFill.Clip => new H263WarpColor(Luma, BlueDifference, RedDifference),
            H263WarpFill.Black => new(Black, Neutral, Neutral),
            H263WarpFill.Gray => new(Neutral, Neutral, Neutral),
            _ => warp.FillColor,
        };
        const int HalfScale = 4;
        const int OtherLumaTaps = 3;
        const int QuarterScale = 16;
        const int InsideChromaWeight = 9;
        const int OutsideChromaWeight = 7;
        const int ChromaRounding = (QuarterScale >> 1) - 1;
        await Assert.That(result.Y[^1]).IsEqualTo((byte)((Luma + (OtherLumaTaps * border.Luma) + 1) / HalfScale));
        await Assert.That(result.U[^1]).IsEqualTo((byte)(((InsideChromaWeight * BlueDifference) + (OutsideChromaWeight * border.BlueDifference) + ChromaRounding) / QuarterScale));
        await Assert.That(result.V[^1]).IsEqualTo((byte)(((InsideChromaWeight * RedDifference) + (OutsideChromaWeight * border.RedDifference) + ChromaRounding) / QuarterScale));
    }

    /// <summary>Builds an extended P picture with a warp and no macroblock data beyond the skip flags.</summary>
    /// <param name="warp">The explicit reference warp.</param>
    /// <returns>The one-macroblock predicted picture.</returns>
    private static byte[] CreateWarpedSkip(in H263ReferenceWarp warp)
    {
        const int BufferBytes = H263ExtendedHeader.MaximumHeaderBytes + 1;
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        var format = H263CustomFormat.ForEncoding(SmallSide, SmallSide, default, H263MotionMode.ExtendedBounded);
        H263PictureHeader.WriteWithCoding(ref writer, format, new(1, default), Quantizer, predictive: true, new(new(H263MotionMode.ExtendedBounded, false), new(true, warp), false));
        writer.Write(1, 1);
        return storage[..writer.Complete()].ToArray();
    }

    /// <summary>Checks that prediction alone reconstructs the picture, with no residual macroblocks.</summary>
    /// <param name="data">The extended picture bitstream.</param>
    /// <param name="cancellationToken">Cancels reading supplemental fields.</param>
    /// <returns>Whether every macroblock contains only a skip flag.</returns>
    private static bool ContainsOnlySkips(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        var reader = new MostSignificantBitReader(data);
        var header = H263PictureHeader.Read(ref reader, default, cancellationToken);
        for (var block = 0; block < header.Format.Columns * header.Format.Rows; block++)
        {
            if (!reader.ReadBit())
            {
                return false;
            }
        }

        return !reader.IsOverrun;
    }

    /// <summary>Decodes one elementary picture into an output frame.</summary>
    /// <param name="decoder">The decoder retaining the previous picture.</param>
    /// <param name="data">The picture bitstream.</param>
    /// <param name="intra">Whether the picture starts an independent group.</param>
    /// <returns>The reconstructed picture.</returns>
    private static VideoFrame Decode(VideoDecoder decoder, ReadOnlySpan<byte> data, bool intra)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, intra ? 0 : 1, 1, intra));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        return output.Single();
    }

    /// <summary>Writes and decodes one predicted picture at a different size.</summary>
    /// <param name="encoder">The sequence encoder.</param>
    /// <param name="decoder">The decoder with the same sequence history.</param>
    /// <param name="source">The new visible picture.</param>
    /// <param name="output">The reusable bitstream buffer.</param>
    /// <param name="cancellationToken">Cancels the encoding.</param>
    /// <returns>The decoded picture.</returns>
    private static VideoFrame EncodeAndDecodeResized(
        H263Encoder encoder,
        VideoDecoder decoder,
        VideoFrame source,
        ArrayBufferWriter<byte> output,
        CancellationToken cancellationToken)
    {
        output.ResetWrittenCount();
        encoder.EncodeResampled(source, output, cancellationToken);
        return Decode(decoder, output.WrittenSpan, intra: false);
    }

    /// <summary>Creates a varied reference picture.</summary>
    /// <param name="side">The visible width and height.</param>
    /// <returns>A square 4:2:0 picture.</returns>
    private static VideoFrame CreateGradient(int side)
    {
        const int Seed = 103;
        var frame = new VideoFrame(side, side, 0);
        var random = new SeededRandom(Seed);
        random.NextBytes(frame.Y);
        random.NextBytes(frame.U);
        random.NextBytes(frame.V);
        return frame;
    }

    /// <summary>Applies Figure P.4 to a square plane, including the clipped border from Figure P.5.</summary>
    /// <param name="reference">The decoded reference samples.</param>
    /// <param name="side">The original plane size.</param>
    /// <param name="target">The plane with twice the original width and height.</param>
    private static void DoublePlane(byte[] reference, int side, byte[] target)
    {
        const int FarWeight = 3;
        const int Shift = 4;
        const int Rounding = 8;
        var stride = side + side;
        for (var index = 0; index < target.Length; index++)
        {
            var column = index % stride;
            var row = index / stride;
            var nearerColumn = column >> 1;
            var nearerRow = row >> 1;
            var otherColumn = Math.Clamp(nearerColumn + ((column & 1) == 0 ? -1 : 1), 0, side - 1);
            var otherRow = Math.Clamp(nearerRow + ((row & 1) == 0 ? -1 : 1), 0, side - 1);
            var nearer = (FarWeight * reference[(nearerRow * side) + nearerColumn]) + reference[(nearerRow * side) + otherColumn];
            var other = (FarWeight * reference[(otherRow * side) + nearerColumn]) + reference[(otherRow * side) + otherColumn];
            target[index] = (byte)(((FarWeight * nearer) + other + Rounding) >> Shift);
        }
    }
}
