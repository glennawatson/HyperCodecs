// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Writes Sorenson Spark picture syntax from the SWF File Format Specification version 19, for hand-built test packets.</summary>
internal static class SorensonSparkPackets
{
    /// <summary>The picture type of an intra picture.</summary>
    internal const int IntraType = 0;

    /// <summary>The picture type of an inter picture.</summary>
    internal const int InterType = 1;

    /// <summary>The picture type of a disposable inter picture.</summary>
    internal const int DisposableType = 2;

    /// <summary>The size code for a custom size in two 8-bit fields.</summary>
    internal const int ByteSizeCode = 0;

    /// <summary>The size code for a custom size in two 16-bit fields.</summary>
    internal const int WordSizeCode = 1;

    /// <summary>The intra constant byte that stands for the middle value 128.</summary>
    internal const byte MiddleConstant = byte.MaxValue;

    /// <summary>The bytes reserved for one test packet.</summary>
    internal const int PacketBytes = 4_096;

    /// <summary>The width of the picture start code.</summary>
    private const int StartCodeBits = 17;

    /// <summary>The width of the version field.</summary>
    private const int VersionBits = 5;

    /// <summary>The width of a byte field.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the size code.</summary>
    private const int SizeCodeBits = 3;

    /// <summary>The width of the picture type.</summary>
    private const int PictureTypeBits = 2;

    /// <summary>The width of the quantizer.</summary>
    private const int QuantizerBits = 5;

    /// <summary>The predicted-picture table index of an inter macroblock with four vectors and no coded chroma.</summary>
    private const int FourVectorIndex = 8;

    /// <summary>The predicted-picture table index of an intra macroblock with no coded chroma.</summary>
    private const int PredictedIntraIndex = 12;

    /// <summary>The bits of the run field of an escape.</summary>
    private const int RunBits = 6;

    /// <summary>The blocks in a macroblock.</summary>
    private const int Blocks = 6;

    /// <summary>The luma blocks in a macroblock.</summary>
    private const int LumaBlocks = 4;

    /// <summary>The coded luma pattern meaning no coded luma block.</summary>
    private const int NoLuma = 0;

    /// <summary>The coded luma pattern meaning only the first luma block has coefficients.</summary>
    private const int FirstLumaOnly = 0b1000;

    /// <summary>Writes a picture header.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="header">The header fields.</param>
    internal static void WriteHeader(scoped ref MostSignificantBitWriter writer, SorensonSparkHeaderFields header)
    {
        writer.Write(1, StartCodeBits);
        writer.Write((uint)header.Version, VersionBits);
        writer.Write(0, ByteBits);
        writer.Write((uint)header.SizeCode, SizeCodeBits);
        if (header.SizeCode is ByteSizeCode or WordSizeCode)
        {
            var fieldBits = header.SizeCode == ByteSizeCode ? ByteBits : ByteBits + ByteBits;
            writer.Write((uint)header.Width, fieldBits);
            writer.Write((uint)header.Height, fieldBits);
        }

        writer.Write((uint)header.PictureType, PictureTypeBits);
        writer.Write(0, 1);
        writer.Write((uint)header.Quantizer, QuantizerBits);
        for (var index = 0; index < header.ExtraBytes; index++)
        {
            writer.Write(1, 1);
            writer.Write((uint)index, ByteBits);
        }

        writer.Write(0, 1);
    }

    /// <summary>Writes an intra macroblock of an intra picture whose six blocks hold only their constant coefficient.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="luma">The constant byte of the four luma blocks.</param>
    /// <param name="chroma">The constant byte of the two chroma blocks.</param>
    internal static void WriteConstantIntra(scoped ref MostSignificantBitWriter writer, byte luma, byte chroma)
    {
        writer.Write(H263PictureCodes.IntraBlockCodes[0], H263PictureCodes.IntraBlockLengths[0]);
        WriteLumaPattern(ref writer, NoLuma);
        WriteConstants(ref writer, luma, chroma);
    }

    /// <summary>Writes a coded intra macroblock in a predicted picture whose six blocks hold only their constant coefficient.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="luma">The constant byte of the four luma blocks.</param>
    /// <param name="chroma">The constant byte of the two chroma blocks.</param>
    internal static void WritePredictedIntra(scoped ref MostSignificantBitWriter writer, byte luma, byte chroma)
    {
        writer.Write(0, 1);
        writer.Write(H263PictureCodes.PredictedBlockCodes[PredictedIntraIndex], H263PictureCodes.PredictedBlockLengths[PredictedIntraIndex]);
        WriteLumaPattern(ref writer, NoLuma);
        WriteConstants(ref writer, luma, chroma);
    }

    /// <summary>Writes an intra macroblock whose first luma block has one more coefficient after its constant, written as an escape.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="escape">How the escape is laid out.</param>
    /// <param name="level">The escaped level.</param>
    internal static void WriteEscapedIntra(scoped ref MostSignificantBitWriter writer, SorensonSparkEscape escape, int level)
    {
        writer.Write(H263PictureCodes.IntraBlockCodes[0], H263PictureCodes.IntraBlockLengths[0]);
        WriteLumaPattern(ref writer, FirstLumaOnly);
        for (var block = 0; block < Blocks; block++)
        {
            writer.Write(block < LumaBlocks ? 0x40U : MiddleConstant, ByteBits);
            if (block == 0)
            {
                WriteEscape(ref writer, escape, level);
            }
        }
    }

    /// <summary>Writes a skipped macroblock of a predicted picture.</summary>
    /// <param name="writer">The packet writer.</param>
    internal static void WriteSkipped(scoped ref MostSignificantBitWriter writer) => writer.Write(1, 1);

    /// <summary>Writes an inter macroblock with four vector differences and no coded blocks.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="differences">The horizontal then vertical difference of each luma block, in half samples.</param>
    internal static void WriteFourVectors(scoped ref MostSignificantBitWriter writer, ReadOnlySpan<int> differences)
    {
        writer.Write(0, 1);
        writer.Write(H263PictureCodes.PredictedBlockCodes[FourVectorIndex], H263PictureCodes.PredictedBlockLengths[FourVectorIndex]);

        // An inter macroblock's luma pattern code is the table entry for the complement of its coded blocks.
        WriteLumaPattern(ref writer, H263PictureCodes.LumaMask);
        foreach (var difference in differences)
        {
            var index = difference + H263MotionRange.DifferenceBias;
            writer.Write(H263PictureCodes.MotionDifferenceCodes[index], H263PictureCodes.MotionDifferenceLengths[index]);
        }
    }

    /// <summary>Builds a packet from the bytes a writer produced.</summary>
    /// <param name="bytes">The written packet.</param>
    /// <returns>A media packet holding the bytes.</returns>
    internal static MediaPacket ToPacket(ReadOnlySpan<byte> bytes)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, false));
        return packet;
    }

    /// <summary>Writes a luma pattern code.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="index">The table index.</param>
    private static void WriteLumaPattern(scoped ref MostSignificantBitWriter writer, int index) =>
        writer.Write(H263PictureCodes.LumaPatternCodes[index], H263PictureCodes.LumaPatternLengths[index]);

    /// <summary>Writes the six intra constant bytes.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="luma">The luma constant byte.</param>
    /// <param name="chroma">The chroma constant byte.</param>
    private static void WriteConstants(scoped ref MostSignificantBitWriter writer, byte luma, byte chroma)
    {
        for (var block = 0; block < Blocks; block++)
        {
            writer.Write(block < LumaBlocks ? luma : chroma, ByteBits);
        }
    }

    /// <summary>Writes a last coefficient with no preceding zeros as an escape.</summary>
    /// <param name="writer">The packet writer.</param>
    /// <param name="escape">How the escape is laid out.</param>
    /// <param name="level">The level.</param>
    private static void WriteEscape(scoped ref MostSignificantBitWriter writer, SorensonSparkEscape escape, int level)
    {
        const int ShortLevelBits = 7;
        const int LongLevelBits = 11;
        writer.Write(H263CoefficientCodes.Codewords[H263CoefficientCodes.Escape], H263CoefficientCodes.Lengths[H263CoefficientCodes.Escape]);
        if (escape != SorensonSparkEscape.Standard)
        {
            writer.Write(escape == SorensonSparkEscape.Long ? 1U : 0U, 1);
        }

        writer.Write(1, 1);
        writer.Write(0, RunBits);
        var levelBits = escape switch
        {
            SorensonSparkEscape.Short => ShortLevelBits,
            SorensonSparkEscape.Long => LongLevelBits,
            _ => ByteBits,
        };
        writer.Write((uint)level & ((1U << levelBits) - 1), levelBits);
    }
}
