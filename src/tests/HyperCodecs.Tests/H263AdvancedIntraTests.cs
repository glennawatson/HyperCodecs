// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks H.263 Annex I directional prediction and group boundaries.</summary>
public sealed class H263AdvancedIntraTests
{
    /// <summary>The side of the two-by-two macroblock test picture.</summary>
    private const int PictureSide = 32;

    /// <summary>The side of a transform block.</summary>
    private const int BlockSide = 8;

    /// <summary>The luma sample predicted by the constant and directional modes.</summary>
    private const byte PredictedSample = 160;

    /// <summary>The neutral luma sample at the start of an independent group.</summary>
    private const byte NeutralSample = 128;

    /// <summary>The initial quantizer in the picture header.</summary>
    private const int PictureQuantizer = 4;

    /// <summary>Checks that an uncoded block keeps its neighbour's reconstructed coefficients across quantizer changes but not group headers.</summary>
    /// <param name="writeGroupHeader">Whether the second row has a group header.</param>
    /// <param name="changeQuantizer">Whether to double the quantizer at the start of the second macroblock.</param>
    /// <param name="expectedLowerRowSample">The predicted sample below the first macroblock.</param>
    /// <param name="cancellationToken">Cancels decoding the test picture.</param>
    /// <returns>The prediction checks.</returns>
    [Test]
    [Arguments(false, false, PredictedSample)]
    [Arguments(false, true, PredictedSample)]
    [Arguments(true, false, NeutralSample)]
    public async Task Decode_UncodedIntraBlocks_KeepReconstructedNeighbour(bool writeGroupHeader, bool changeQuantizer, byte expectedLowerRowSample, CancellationToken cancellationToken)
    {
        var picture = Decode(CreatePicture(writeGroupHeader, changeQuantizer), cancellationToken);
        const int FirstAffectedRowOffset = BlockSide * PictureSide;
        var previousBlock = picture.Y[FirstAffectedRowOffset + BlockSide];
        var inheritedBlock = picture.Y[FirstAffectedRowOffset + H263Format.MacroblockSide];
        var belowBlock = picture.Y[(H263Format.MacroblockSide * PictureSide) + BlockSide];
        await Assert.That(previousBlock).IsGreaterThan(PredictedSample);
        await Assert.That(inheritedBlock).IsEqualTo(previousBlock);
        await Assert.That(belowBlock).IsEqualTo(expectedLowerRowSample);
    }

    /// <summary>Checks that each encoder option signals its predictor and preserves a flat picture.</summary>
    /// <param name="predictionMode">The coefficient predictor.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>The wire and display checks.</returns>
    [Test]
    [Arguments(H263IntraPrediction.ConstantCoefficient)]
    [Arguments(H263IntraPrediction.FromAbove)]
    [Arguments(H263IntraPrediction.FromLeft)]
    public async Task Encode_AdvancedIntra_WritesSelectedPredictionMode(H263IntraPrediction predictionMode, CancellationToken cancellationToken)
    {
        var encoder = H263Encoder.Create(PictureSide, PictureSide, PictureQuantizer, new(H263MotionMode.ExtendedBounded, default, default, false, predictionMode));
        var picture = new VideoFrame(PictureSide, PictureSide, 0);
        picture.Y.AsSpan().Fill(PredictedSample);
        picture.U.AsSpan().Fill(PredictedSample);
        picture.V.AsSpan().Fill(PredictedSample);
        var data = new ArrayBufferWriter<byte>();
        _ = encoder.Encode(picture, false, data, cancellationToken);
        var reader = new MostSignificantBitReader(data.WrittenSpan);
        var header = H263PictureHeader.Read(ref reader, default, cancellationToken);
        var quantizer = header.Quantizer;
        var macroblock = H263Macroblock.Read(ref reader, predictive: false, header.Options, ref quantizer);
        var decoded = Decode(data.WrittenSpan, cancellationToken);
        await Assert.That(header.Options.UsesAdvancedIntra).IsTrue();
        await Assert.That(macroblock.IntraPrediction).IsEqualTo(predictionMode);
        await Assert.That(decoded.Y.AsSpan().ContainsAnyExcept(PredictedSample)).IsFalse();
        await Assert.That(decoded.U.AsSpan().ContainsAnyExcept(PredictedSample)).IsFalse();
        await Assert.That(decoded.V.AsSpan().ContainsAnyExcept(PredictedSample)).IsFalse();
    }

    /// <summary>Builds a picture with an isolated vertical coefficient followed by uncoded blocks.</summary>
    /// <param name="writeGroupHeader">Whether the second row starts a separate prediction group.</param>
    /// <param name="changeQuantizer">Whether the second macroblock changes the quantizer using Annex T.</param>
    /// <returns>The coded picture.</returns>
    private static byte[] CreatePicture(bool writeGroupHeader, bool changeQuantizer)
    {
        const int BufferLength = 64;
        const int Table12FourthLumaBlock = 0b00101;
        const int Table12FourthLumaBits = 5;
        const int FromLeftCode = 0b11;
        const int FromAboveCode = 0b10;
        Span<byte> output = stackalloc byte[BufferLength];
        var writer = new MostSignificantBitWriter(output);
        var format = H263CustomFormat.ForEncoding(PictureSide, PictureSide, default, H263MotionMode.ExtendedBounded);
        var coding = new H263PictureCoding(new(H263MotionMode.ExtendedBounded, false), default, changeQuantizer) { UsesAdvancedIntra = true };
        H263PictureHeader.WriteWithCoding(ref writer, format, default, PictureQuantizer, predictive: false, coding);
        writer.Write(1, 1);
        writer.Write(0, 1);
        writer.Write(Table12FourthLumaBlock, Table12FourthLumaBits);
        WriteEscapedLevel(ref writer, last: false, 0, 0x20);
        WriteEscapedLevel(ref writer, last: true, 1, 0x08);
        WriteUncodedMacroblock(ref writer, FromLeftCode, changeQuantizer);
        if (writeGroupHeader)
        {
            const int GroupStartBits = 17;
            const int GroupNumberBits = 5;
            const int FrameIdentifierBits = 2;
            writer.Write(1, GroupStartBits);
            writer.Write(1, GroupNumberBits);
            writer.Write(0, FrameIdentifierBits);
            writer.Write(PictureQuantizer, H263GroupHeader.QuantizerBits);
        }

        WriteUncodedMacroblock(ref writer, FromAboveCode, false);
        WriteUncodedMacroblock(ref writer, FromAboveCode, false);
        return output[..writer.Complete()].ToArray();
    }

    /// <summary>Writes an Annex I Table I.2 escape followed by its run and signed level.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="last">Whether this event terminates the block.</param>
    /// <param name="run">The preceding zero coefficients.</param>
    /// <param name="level">The signed wire level.</param>
    private static void WriteEscapedLevel(scoped ref MostSignificantBitWriter writer, bool last, uint run, uint level)
    {
        const int EscapeCode = 0b0000011;
        const int EscapeBits = 7;
        const int RunBits = 6;
        const int LevelBits = 8;
        writer.Write(EscapeCode, EscapeBits);
        writer.Write(last ? 1U : 0U, 1);
        writer.Write(run, RunBits);
        writer.Write(level, LevelBits);
    }

    /// <summary>Writes a directional macroblock without any coefficient events.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="directionCode">The two-bit Table I.1 predictor code.</param>
    /// <param name="changeQuantizer">Whether to write an absolute quantizer update after the block flags.</param>
    private static void WriteUncodedMacroblock(scoped ref MostSignificantBitWriter writer, uint directionCode, bool changeQuantizer)
    {
        const int DirectionBits = 2;
        const int IntraQuantizerModeBits = 4;
        const int UncodedLumaCode = 0b0011;
        const int UncodedLumaBits = 4;
        writer.Write(1, changeQuantizer ? IntraQuantizerModeBits : 1);
        writer.Write(directionCode, DirectionBits);
        writer.Write(UncodedLumaCode, UncodedLumaBits);
        if (!changeQuantizer)
        {
            return;
        }

        const int UpdatedQuantizer = PictureQuantizer + PictureQuantizer;
        writer.Write(UpdatedQuantizer, 1 + H263GroupHeader.QuantizerBits);
    }

    /// <summary>Decodes the independent picture through the video decoder entry point.</summary>
    /// <param name="data">The coded picture.</param>
    /// <param name="cancellationToken">Cancels decoding the picture.</param>
    /// <returns>The displayed picture.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not selected.</exception>
    private static VideoFrame Decode(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, PictureSide, PictureSide, default)) as H263Decoder
            ?? throw new InvalidOperationException("The H.263 decoder was not selected.");
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 1, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output, cancellationToken);
        return output.Single();
    }
}
