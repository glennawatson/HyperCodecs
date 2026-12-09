// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks overlapped motion, four-vector syntax, and slice boundaries in Annex F.</summary>
public sealed class H263AdvancedPredictionTests
{
    /// <summary>The height of the one-row example.</summary>
    private const int Height = H263Format.MacroblockSide;

    /// <summary>The width of two macroblocks.</summary>
    private const int Width = Height + Height;

    /// <summary>The first macroblock's reconstructed luma.</summary>
    private const byte DarkSample = 32;

    /// <summary>The second macroblock's reconstructed luma.</summary>
    private const byte LightSample = 160;

    /// <summary>The expected blend of six parts dark and two parts light.</summary>
    private const byte BlendedSample = 64;

    /// <summary>The quantizer written in the test pictures.</summary>
    private const int Quantizer = 1;

    /// <summary>Checks the asymmetric rounding thresholds of Table F.1 on both sides of zero.</summary>
    /// <param name="lumaSum">The sum of the four half-luma-pixel components.</param>
    /// <param name="expected">The resulting half-chroma-pixel displacement.</param>
    /// <returns>The chroma displacement checks.</returns>
    [Test]
    [Arguments(-17, -2)]
    [Arguments(-14, -2)]
    [Arguments(-13, -1)]
    [Arguments(-3, -1)]
    [Arguments(-2, 0)]
    [Arguments(2, 0)]
    [Arguments(3, 1)]
    [Arguments(13, 1)]
    [Arguments(14, 2)]
    public async Task DeriveChroma_FractionalVectorSum_UsesAnnexFRounding(int lumaSum, int expected)
    {
        var vectors = new H263LumaMotion(new(lumaSum, lumaSum), default, default, default);
        var chroma = vectors.GetChroma();
        await Assert.That(chroma).IsEqualTo(new(expected, expected));
    }

    /// <summary>Checks that a skipped macroblock still uses overlapped prediction unless a slice separates it from its neighbour.</summary>
    /// <param name="separateSlices">Whether a slice boundary separates the two macroblocks.</param>
    /// <param name="expected">The luma sample at the neighbour's boundary.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>The decoded luma and chroma checks.</returns>
    [Test]
    [Arguments(false, BlendedSample)]
    [Arguments(true, DarkSample)]
    public async Task Decode_SkippedMacroblock_UsesOnlyInSegmentOverlap(bool separateSlices, byte expected, CancellationToken cancellationToken)
    {
        var frame = MakeReference();
        var encoded = new ArrayBufferWriter<byte>();
        var encoder = H263Encoder.Create(Width, Height, Quantizer, new(H263MotionMode.ExtendedBounded, default, default, false, H263IntraPrediction.Disabled));
        _ = encoder.Encode(frame, false, encoded, cancellationToken);
        using var decoder = MakeDecoder();
        _ = Decode(decoder, encoded.WrittenSpan, cancellationToken);
        var predicted = Decode(decoder, MakePredictedPacket(separateSlices), cancellationToken);
        await Assert.That(predicted.Y[Height - 1]).IsEqualTo(expected);
        await Assert.That(predicted.Y[0]).IsEqualTo(DarkSample);
        await Assert.That(predicted.U.AsSpan().SequenceEqual(frame.U)).IsTrue();
        await Assert.That(predicted.V.AsSpan().SequenceEqual(frame.V)).IsTrue();
    }

    /// <summary>Checks that the public four-vector option writes the combined vector and quantizer mode.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding the test packets.</param>
    /// <returns>The wire mode and decoded picture checks.</returns>
    [Test]
    public async Task Encode_BlockVectorsAndQuantizer_UsesExtendedMacroblockMode(CancellationToken cancellationToken)
    {
        const byte UpdatedQuantizer = 3;
        var frame = MakeReference();
        var options = new H263EncoderOptions(H263MotionMode.ExtendedBounded, default, default, true, H263IntraPrediction.Disabled) { AdvancedPrediction = H263AdvancedPredictionMode.BlockVectors };
        var encoder = H263Encoder.Create(Width, Height, Quantizer, options);
        var encoded = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(frame, false, encoded, cancellationToken);
        using var decoder = MakeDecoder();
        _ = Decode(decoder, encoded.WrittenSpan, cancellationToken);
        encoded.ResetWrittenCount();
        frame.Y.AsSpan().Fill(LightSample);
        _ = encoder.Encode(frame, false, [UpdatedQuantizer, UpdatedQuantizer], encoded, cancellationToken);
        var bits = new MostSignificantBitReader(encoded.WrittenSpan);
        var header = H263PictureHeader.Read(ref bits, default, cancellationToken);
        var quantizer = header.Quantizer;
        var macroblock = H263Macroblock.Read(ref bits, true, header.Options, ref quantizer);
        var decoded = Decode(decoder, encoded.WrittenSpan, cancellationToken);
        await Assert.That(header.Motion.UsesAdvancedPrediction).IsTrue();
        await Assert.That(macroblock.Mode).IsEqualTo(H263MacroblockMode.InterWithFourVectorsAndQuantizer);
        await Assert.That(quantizer).IsEqualTo((int)UpdatedQuantizer);
        await Assert.That(decoded.Y[^1]).IsEqualTo(LightSample);
    }

    /// <summary>Creates adjacent flat luma macroblocks, with neutral chroma.</summary>
    /// <returns>The reference source picture.</returns>
    private static VideoFrame MakeReference()
    {
        const byte NeutralSample = 128;
        var frame = new VideoFrame(Width, Height, 0);
        frame.U.AsSpan().Fill(NeutralSample);
        frame.V.AsSpan().Fill(NeutralSample);
        for (var row = 0; row < Height; row++)
        {
            var samples = frame.Y.AsSpan(row * Width, Width);
            samples[..Height].Fill(DarkSample);
            samples[Height..].Fill(LightSample);
        }

        return frame;
    }

    /// <summary>Writes a skip and then a coded macroblock with eight pixels of rightward motion.</summary>
    /// <param name="separateSlices">Whether the two macroblocks occupy separate slices.</param>
    /// <returns>The Annex F test packet.</returns>
    private static byte[] MakePredictedPacket(bool separateSlices)
    {
        const int BufferBytes = 64;
        const uint EmptyInterPatterns = 0b0111;
        const int EmptyInterPatternsLength = 4;
        const uint RightwardMotion = 0b00000011000;
        const int RightwardMotionLength = 11;
        Span<byte> bytes = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(bytes);
        var format = H263CustomFormat.ForEncoding(Width, Height, default, H263MotionMode.ExtendedBounded);
        var motion = new H263PictureMotion(H263MotionMode.ExtendedBounded, false) { UsesAdvancedPrediction = true };
        var coding = new H263PictureCoding(motion, default, false) { Slices = separateSlices ? new(1, 0, false) : default };
        H263PictureHeader.WriteWithCoding(ref writer, format, default, Quantizer, true, coding);
        if (separateSlices)
        {
            H263SliceHeaders.Write(ref writer, format.Geometry, new(0, 0, Quantizer), true, 0);
        }

        writer.Write(1, 1);
        if (separateSlices)
        {
            H263SliceHeaders.Write(ref writer, format.Geometry, new(1, 0, Quantizer), false, 0);
        }

        writer.Write(EmptyInterPatterns, EmptyInterPatternsLength);
        writer.Write(RightwardMotion, RightwardMotionLength);
        writer.Write(1, 1);
        return bytes[..writer.Complete()].ToArray();
    }

    /// <summary>Creates the decoder through the public video dispatch.</summary>
    /// <returns>The decoder for the test track.</returns>
    private static H263Decoder MakeDecoder() => (H263Decoder)Required.Value(VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default)));

    /// <summary>Decodes a single picture packet.</summary>
    /// <param name="decoder">The decoder retaining reference state.</param>
    /// <param name="bytes">The coded picture payload.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The displayed frame.</returns>
    private static VideoFrame Decode(H263Decoder decoder, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 1, false));
        List<VideoFrame> pictures = [];
        decoder.Decode(packet, pictures, cancellationToken);
        return pictures[0];
    }
}
