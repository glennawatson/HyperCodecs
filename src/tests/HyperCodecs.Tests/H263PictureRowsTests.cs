// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests how the rows of an H.263 picture are read.</summary>
public sealed class H263PictureRowsTests
{
    /// <summary>The width and height of the test picture.</summary>
    private const int Side = 16;

    /// <summary>The quantizer of the test.</summary>
    private const int Quantizer = 8;

    /// <summary>The width and height of the grouped picture.</summary>
    private const int TwoSides = Side + Side;

    /// <summary>Checks that coefficient prediction without a coefficient history is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadResidual_IntraPredictionWithoutHistory_ThrowsInvalidOperation() =>
        await Assert.That(static () => Read()).ThrowsExactly<InvalidOperationException>();

    /// <summary>Checks that a picture with a group header before its second row and no coefficient prediction is decoded.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The decoder was not made.</exception>
    [Test]
    public async Task Decode_GroupHeaderWithoutCoefficientPrediction_GivesThePicture()
    {
        using var decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, TwoSides, TwoSides, default))
            ?? throw new InvalidOperationException("The H.263 decoder was not made.");
        var data = CreateGroupedPicture();
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 1, true));
        List<VideoFrame> output = [];
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Builds a two by two macroblock intra picture whose second row starts with a group header.</summary>
    /// <returns>The coded picture.</returns>
    private static byte[] CreateGroupedPicture()
    {
        const int BufferLength = 128;
        const int GroupStartBits = 17;
        const int GroupNumberBits = 5;
        const int FrameIdentifierBits = 2;
        Span<byte> output = stackalloc byte[BufferLength];
        var writer = new MostSignificantBitWriter(output);
        var format = H263CustomFormat.ForEncoding(TwoSides, TwoSides, default, H263MotionMode.ExtendedBounded);
        var coding = new H263PictureCoding(new(H263MotionMode.ExtendedBounded, false), default, false);
        H263PictureHeader.WriteWithCoding(ref writer, format, default, Quantizer, predictive: false, coding);
        WriteFlatMacroblock(ref writer);
        WriteFlatMacroblock(ref writer);
        writer.Write(1, GroupStartBits);
        writer.Write(1, GroupNumberBits);
        writer.Write(0, FrameIdentifierBits);
        writer.Write(Quantizer, H263GroupHeader.QuantizerBits);
        WriteFlatMacroblock(ref writer);
        WriteFlatMacroblock(ref writer);
        return output[..writer.Complete()].ToArray();
    }

    /// <summary>Writes an intra macroblock with six neutral constant coefficients.</summary>
    /// <param name="writer">The picture bit writer.</param>
    private static void WriteFlatMacroblock(scoped ref MostSignificantBitWriter writer)
    {
        const uint EmptyLumaPattern = 0b0011;
        const int LumaPatternBits = 4;
        const int ConstantBits = 8;
        writer.Write(1, 1);
        writer.Write(EmptyLumaPattern, LumaPatternBits);
        for (var block = 0; block < H263ResidualBlocks.TotalBlocks; block++)
        {
            writer.Write(byte.MaxValue, ConstantBits);
        }
    }

    /// <summary>Reads the residual of a macroblock that asks for intra prediction, with no history.</summary>
    private static void Read()
    {
        var bits = new MostSignificantBitReader(new byte[Side]);
        var macroblock = new H263Macroblock(default, 0) { IntraPrediction = H263IntraPrediction.FromLeft };
        H263PictureRows.ReadResidual(ref bits, new(Side, Side, 0), default, macroblock, Quantizer, default, null);
    }
}
