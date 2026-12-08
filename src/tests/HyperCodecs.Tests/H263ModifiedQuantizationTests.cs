// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks H.263 Annex T syntax and its use by the picture reader and writer.</summary>
public sealed class H263ModifiedQuantizationTests
{
    /// <summary>The initial luma quantizer before a macroblock update.</summary>
    private const int PictureQuantizer = 8;

    /// <summary>Checks an extended residual and an absolute quantizer change through the public encoder and decoder.</summary>
    /// <param name="cancellationToken">Cancels writing or parsing the test pictures.</param>
    /// <returns>The coded quantizer and reconstructed sample checks.</returns>
    /// <exception cref="InvalidOperationException">The decoder could not be opened.</exception>
    [Test]
    public async Task Encode_ModifiedQuantization_ChangesQuantizerAndPreservesLargeResidual(CancellationToken cancellationToken)
    {
        const int Height = H263Format.MacroblockSide;
        const int Width = Height + Height;
        const int CoarseQuantizer = 22;
        const byte LightSample = 224;
        const byte DarkSample = 32;
        const int FineChromaCoefficient = -1_537;
        var encoder = new H263Encoder(Width, Height, PictureQuantizer, H263MotionMode.ExtendedBounded, default, default, useModifiedQuantization: true);
        var bytes = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(FlatPicture(Width, Height, LightSample), false, bytes, cancellationToken);
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default))
            ?? throw new InvalidOperationException("The H.263 decoder was not selected.");
        _ = Decode(decoder, bytes.WrittenSpan, intra: true);
        bytes.ResetWrittenCount();
        ReadOnlySpan<byte> quantizers = [1, CoarseQuantizer];
        _ = encoder.Encode(FlatPicture(Width, Height, DarkSample), false, quantizers, bytes, cancellationToken);
        var result = Decode(decoder, bytes.WrittenSpan, intra: false);
        var decoded = InspectPrediction(bytes.WrittenSpan, cancellationToken);

        await Assert.That(decoded.UsesModifiedQuantization).IsTrue();
        await Assert.That(decoded.FirstQuantizer).IsEqualTo(1);
        await Assert.That(decoded.SecondQuantizer).IsEqualTo(CoarseQuantizer);
        await Assert.That(decoded.FirstCoefficient).IsEqualTo(FineChromaCoefficient);
        await Assert.That(result.Y[0]).IsEqualTo(DarkSample);
        await Assert.That(result.U[0]).IsEqualTo(DarkSample);
        await Assert.That(result.V[0]).IsEqualTo(DarkSample);
    }

    /// <summary>Checks that intra pictures with quantizer changes of one step down, one step up and a long jump are written.</summary>
    /// <param name="first">The quantizer of the first macroblock.</param>
    /// <param name="second">The quantizer of the second macroblock.</param>
    /// <param name="cancellationToken">Cancels writing the picture.</param>
    /// <returns>The size check.</returns>
    [Test]
    [Arguments(7, 8)]
    [Arguments(9, 30)]
    public async Task Encode_IntraPictureWithQuantizerChanges_IsWritten(byte first, byte second, CancellationToken cancellationToken)
    {
        const int Height = H263Format.MacroblockSide;
        const int Width = Height + Height;
        const byte Sample = 100;
        var encoder = new H263Encoder(Width, Height, PictureQuantizer, H263MotionMode.ExtendedBounded, default, default, useModifiedQuantization: true);
        var bytes = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> quantizers = [first, second];
        _ = encoder.Encode(FlatPicture(Width, Height, Sample), true, quantizers, bytes, cancellationToken);
        await Assert.That(bytes.WrittenCount).IsGreaterThan(0);
    }

    /// <summary>Checks Annex T's rejection of reserved or redundant escapes.</summary>
    /// <param name="level">The value represented by the escape.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="extended">Whether to write the extended escape marker.</param>
    /// <returns>The invalid data check.</returns>
    [Test]
    [Arguments(1, 1, false)]
    [Arguments(-128, 8, true)]
    [Arguments(-127, 1, true)]
    [Arguments(512, 7, true)]
    public async Task Decode_ModifiedQuantization_RejectsInvalidEscapes(int level, int quantizer, bool extended) =>
        await Assert.That(() => ReadEscapedBlock(level, quantizer, extended)).Throws<InvalidDataException>();

    /// <summary>Reads the encoder's two macroblocks without relying on the reconstructed display samples.</summary>
    /// <param name="data">The predicted picture packet.</param>
    /// <param name="cancellationToken">Cancels the header read.</param>
    /// <returns>The mode, quantizer updates, and first coefficient.</returns>
    private static QuantizerInspection InspectPrediction(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        var reader = new MostSignificantBitReader(data);
        var header = H263PictureHeader.Read(ref reader, default, cancellationToken);
        var quantizer = header.Quantizer;
        var firstMacroblock = H263Macroblock.Read(ref reader, predictive: true, header.Options, ref quantizer);
        var firstQuantizer = quantizer;
        const int ZeroVectorBits = 2;
        reader.Skip(ZeroVectorBits);
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        var firstCoefficient = 0;
        for (var block = 0; block < H263ResidualBlocks.TotalBlocks; block++)
        {
            var blockMask = 1 << (H263ResidualBlocks.TotalBlocks - 1 - block);
            if ((firstMacroblock.BlockMask & blockMask) == 0)
            {
                continue;
            }

            var componentQuantizer = block < H263ResidualBlocks.LumaBlocks ? quantizer : H263ModifiedQuantization.GetChromaQuantizer(quantizer);
            _ = H263Coefficients.Read(ref reader, coefficients, componentQuantizer, 0, modifiedQuantization: true);
            firstCoefficient = coefficients[0];
        }

        _ = H263Macroblock.Read(ref reader, predictive: true, header.Options, ref quantizer);
        return new(header.Options.UsesModifiedQuantization, firstQuantizer, quantizer, firstCoefficient);
    }

    /// <summary>Reads an independently constructed escape in a single-coefficient block.</summary>
    /// <param name="level">The coefficient level to encode.</param>
    /// <param name="quantizer">The component's quantizer.</param>
    /// <param name="extended">Whether to encode an eleven-bit level after the escape marker.</param>
    private static void ReadEscapedBlock(int level, int quantizer, bool extended)
    {
        const int BufferBytes = 8;
        const int EscapeBits = 7;
        const int EscapeCode = 3;
        const int RunBits = 6;
        const int LevelBits = 8;
        const int ExtendedBits = 11;
        const int Rotation = 5;
        Span<byte> bytes = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(bytes);
        writer.Write(EscapeCode, EscapeBits);
        writer.Write(1, 1);
        writer.Write(0, RunBits);
        writer.Write(extended ? H263ModifiedQuantization.ExtendedLevelMarker : unchecked((byte)level), LevelBits);
        if (extended)
        {
            const uint LevelMask = (1U << ExtendedBits) - 1;
            const int RemainingBits = ExtendedBits - Rotation;
            var signedBits = (uint)level & LevelMask;
            writer.Write(((signedBits << RemainingBits) | (signedBits >> Rotation)) & LevelMask, ExtendedBits);
        }

        var reader = new MostSignificantBitReader(bytes[..writer.Complete()]);
        Span<int> coefficients = stackalloc int[JpegDiscreteCosineTransformOrder.Coefficients];
        _ = H263Coefficients.Read(ref reader, coefficients, quantizer, 0, modifiedQuantization: true);
    }

    /// <summary>Decodes one picture, retaining the decoder's reference for the next call.</summary>
    /// <param name="decoder">The sequence decoder.</param>
    /// <param name="data">The coded picture.</param>
    /// <param name="intra">Whether the picture begins a group.</param>
    /// <returns>The visible picture.</returns>
    private static VideoFrame Decode(VideoDecoder decoder, ReadOnlySpan<byte> data, bool intra)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, intra ? 0 : 1, 1, intra));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        return output.Single();
    }

    /// <summary>Creates a flat picture that needs only a constant intra coefficient.</summary>
    /// <param name="width">The width in luma samples.</param>
    /// <param name="height">The height in luma samples.</param>
    /// <param name="sample">The value of all samples.</param>
    /// <returns>The populated picture.</returns>
    private static VideoFrame FlatPicture(int width, int height, byte sample)
    {
        var picture = new VideoFrame(width, height, 0);
        picture.Y.AsSpan().Fill(sample);
        picture.U.AsSpan().Fill(sample);
        picture.V.AsSpan().Fill(sample);
        return picture;
    }

    /// <summary>The values recovered from the encoder's two-macroblock picture.</summary>
    /// <param name="UsesModifiedQuantization">The flag signalled in OPPTYPE.</param>
    /// <param name="FirstQuantizer">The first block's luma quantizer.</param>
    /// <param name="SecondQuantizer">The second block's luma quantizer.</param>
    /// <param name="FirstCoefficient">The first macroblock's constant coefficient in its last coded transform block.</param>
    private readonly record struct QuantizerInspection(bool UsesModifiedQuantization, int FirstQuantizer, int SecondQuantizer, int FirstCoefficient);
}
