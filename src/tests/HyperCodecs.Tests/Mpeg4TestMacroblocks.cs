// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;
using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Writes the syntax of hand-made MPEG-4 macroblocks with the code tables the decoder reads with.</summary>
internal static class Mpeg4TestMacroblocks
{
    /// <summary>The number of blocks in a macroblock.</summary>
    internal const int BlockCount = 6;

    /// <summary>The number of luminance blocks in a macroblock.</summary>
    internal const int LuminanceBlockCount = 4;

    /// <summary>The coefficient table of intra blocks.</summary>
    internal const int IntraTable = 0;

    /// <summary>The coefficient table of inter blocks.</summary>
    internal const int InterTable = 1;

    /// <summary>The reversible coefficient table of intra blocks.</summary>
    internal const int ReversibleIntraTable = 2;

    /// <summary>The reversible coefficient table of inter blocks.</summary>
    internal const int ReversibleInterTable = 3;

    /// <summary>The bits of a run in a third escape.</summary>
    private const int EscapeRunBits = 6;

    /// <summary>The bits of a level in a third escape.</summary>
    private const int EscapeLevelBits = 12;

    /// <summary>The bits of a level in a reversible escape.</summary>
    private const int ReversibleLevelBits = 11;

    /// <summary>The bits that end a reversible escape.</summary>
    private const int ReversibleEndBits = 5;

    /// <summary>The value of the bits that end a reversible escape.</summary>
    private const int ReversibleEnd = 0x10;

    /// <summary>The size above which a constant coefficient difference has a marker.</summary>
    private const int MarkerSize = 8;

    /// <summary>The bits of a quantiser change.</summary>
    private const int QuantiserChangeBits = 2;

    /// <summary>The first group of intra types in a predicted picture's type code.</summary>
    private const int IntraGroup = 3;

    /// <summary>The symbols of a predicted picture's type code in each group.</summary>
    private const int GroupSize = 4;

    /// <summary>The symbol of the stuffing code in a predicted picture's type code.</summary>
    private const int StuffingSymbol = 20;

    /// <summary>The coded block pattern bit of the first block.</summary>
    private const int FirstBlockBit = 32;

    /// <summary>The bits of a coded block pattern in a bidirectional macroblock.</summary>
    private const int PatternBits = 6;

    /// <summary>The luminance pattern with every block coded.</summary>
    private const int FullLuma = 15;

    /// <summary>The motion vector difference code of +32, which has no H.263 code.</summary>
    private const int LargestDifference = 32;

    /// <summary>The code length of the largest motion vector difference.</summary>
    private const int LargestDifferenceLength = 13;

    /// <summary>The code word of the largest motion vector difference.</summary>
    private const int LargestDifferenceCode = 4;

    /// <summary>The index of the first motion vector difference.</summary>
    private const int FirstDifference = 32;

    /// <summary>Gets the code lengths of the luminance constant coefficient sizes.</summary>
    private static ReadOnlySpan<byte> LuminanceSizeLengths => [0x03, 0x02, 0x02, 0x03, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B];

    /// <summary>Gets the code words of the luminance constant coefficient sizes.</summary>
    private static ReadOnlySpan<uint> LuminanceSizeCodes => [0x3, 0x3, 0x2, 0x2, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1];

    /// <summary>Gets the code lengths of the chrominance constant coefficient sizes.</summary>
    private static ReadOnlySpan<byte> ChrominanceSizeLengths => [0x02, 0x02, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C];

    /// <summary>Gets the code words of the chrominance constant coefficient sizes.</summary>
    private static ReadOnlySpan<uint> ChrominanceSizeCodes => [0x3, 0x2, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1, 0x1];

    /// <summary>Gets the code lengths of the bidirectional macroblock types: direct, interpolated, backward, forward.</summary>
    private static ReadOnlySpan<byte> BidirectionalLengths => [0x01, 0x02, 0x03, 0x04];

    /// <summary>Gets the code words of the bidirectional macroblock types.</summary>
    private static ReadOnlySpan<uint> BidirectionalCodes => [1, 1, 1, 1];

    /// <summary>Writes an intra macroblock of an intra plane, or the part of one in a predicted plane that follows its type code.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="inIntraPlane">Whether the plane is an intra plane, which writes the type code.</param>
    internal static void Intra(Mpeg4TestBits bits, Mpeg4TestIntra macroblock, Mpeg4TestLayer layer, bool inIntraPlane)
    {
        var symbol = (macroblock.QuantiserChange is null ? 0 : GroupSize) + macroblock.Chroma;
        if (inIntraPlane)
        {
            bits.Code(H263PictureCodes.IntraBlockLengths, H263PictureCodes.IntraBlockCodes, symbol);
        }

        bits.Flag(macroblock.PredictDetailCoefficients);
        bits.Code(H263PictureCodes.LumaPatternLengths, H263PictureCodes.LumaPatternCodes, macroblock.Luma);
        if (macroblock.QuantiserChange is { } change)
        {
            bits.Write(change, QuantiserChangeBits);
        }

        if (layer.Interlaced)
        {
            bits.Flag(macroblock.FieldTransform);
        }

        Blocks(bits, macroblock, macroblock.UsesConstantCode);
    }

    /// <summary>Writes the type code of an intra macroblock in a predicted plane.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="macroblock">The macroblock.</param>
    internal static void IntraInPredicted(Mpeg4TestBits bits, Mpeg4TestIntra macroblock)
    {
        bits.Flag(false);
        var group = IntraGroup + (macroblock.QuantiserChange is null ? 0 : 1);
        bits.Code(H263PictureCodes.PredictedBlockLengths, H263PictureCodes.PredictedBlockCodes, (group * GroupSize) + macroblock.Chroma);
    }

    /// <summary>Writes the not coded flag and type code of an inter macroblock of a predicted plane.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="group">The type group: 0 inter, 1 inter with a quantiser change, 2 four vectors.</param>
    /// <param name="chroma">The coded flags of the chroma blocks.</param>
    internal static void PredictedType(Mpeg4TestBits bits, int group, int chroma)
    {
        bits.Flag(false);
        bits.Code(H263PictureCodes.PredictedBlockLengths, H263PictureCodes.PredictedBlockCodes, (group * GroupSize) + chroma);
    }

    /// <summary>Writes the stuffing code that may stand in place of a macroblock of a predicted plane.</summary>
    /// <param name="bits">The writer.</param>
    internal static void PredictedStuffing(Mpeg4TestBits bits)
    {
        bits.Flag(false);
        bits.Code(H263PictureCodes.PredictedBlockLengths, H263PictureCodes.PredictedBlockCodes, StuffingSymbol);
    }

    /// <summary>Writes the code of the coded block pattern of an inter macroblock.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="luma">The coded flags of the luminance blocks, the first block in bit 3.</param>
    internal static void InterLumaPattern(Mpeg4TestBits bits, int luma) =>
        bits.Code(H263PictureCodes.LumaPatternLengths, H263PictureCodes.LumaPatternCodes, FullLuma - luma);

    /// <summary>Writes the macroblock type and pattern of a coded bidirectional macroblock.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="type">The type: 0 direct, 1 interpolated, 2 backward, 3 forward.</param>
    /// <param name="pattern">The coded block pattern, or <see langword="null"/> for none.</param>
    internal static void BidirectionalType(Mpeg4TestBits bits, int type, int? pattern)
    {
        bits.Flag(false);
        bits.Flag(pattern is null);
        bits.Code(BidirectionalLengths, BidirectionalCodes, type);
        if (pattern is { } value)
        {
            bits.Write(value, PatternBits);
        }
    }

    /// <summary>Writes the code and residual bits of one motion vector component difference.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="difference">The difference from the prediction.</param>
    /// <param name="rangeCode">The motion vector range code, from 1 to 7.</param>
    internal static void Motion(Mpeg4TestBits bits, int difference, int rangeCode)
    {
        var shift = rangeCode - 1;
        var magnitude = Math.Abs(difference);
        var code = magnitude == 0 ? 0 : (((magnitude - 1) >> shift) + 1) * Math.Sign(difference);
        if (code == LargestDifference)
        {
            bits.Write(LargestDifferenceCode, LargestDifferenceLength);
        }
        else
        {
            bits.Code(H263PictureCodes.MotionDifferenceLengths, H263PictureCodes.MotionDifferenceCodes, code + FirstDifference);
        }

        if (magnitude != 0 && shift != 0)
        {
            bits.Write((magnitude - 1) & ((1 << shift) - 1), shift);
        }
    }

    /// <summary>Writes the six blocks of a macroblock.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="useConstantCode">Whether intra blocks have a code for the constant coefficient.</param>
    internal static void Blocks(Mpeg4TestBits bits, Mpeg4TestIntra macroblock, bool useConstantCode)
    {
        var pattern = (macroblock.Luma << 2) | macroblock.Chroma;
        for (var block = 0; block < BlockCount; block++)
        {
            var spec = macroblock.Blocks[block];
            if (useConstantCode)
            {
                Constant(bits, spec.Constant, block < LuminanceBlockCount);
            }

            if ((pattern & (FirstBlockBit >> block)) != 0)
            {
                Events(bits, macroblock.Table, spec.Events);
            }
        }
    }

    /// <summary>Writes the coefficient events of one block.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="table">The coefficient table.</param>
    /// <param name="events">The events; the last must end the block.</param>
    internal static void Events(Mpeg4TestBits bits, int table, IEnumerable<Mpeg4TestEvent> events)
    {
        var codeTable = Tables(table);
        foreach (var coefficient in events)
        {
            Event(bits, codeTable.Lengths, codeTable.Codes, coefficient);
        }
    }

    /// <summary>Writes the difference of an intra block's constant coefficient.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="difference">The difference.</param>
    /// <param name="luminance">Whether the block is a luminance block.</param>
    internal static void Constant(Mpeg4TestBits bits, int difference, bool luminance)
    {
        var magnitude = Math.Abs(difference);
        var size = magnitude == 0 ? 0 : System.Numerics.BitOperations.Log2((uint)magnitude) + 1;
        if (luminance)
        {
            bits.Code(LuminanceSizeLengths, LuminanceSizeCodes, size);
        }
        else
        {
            bits.Code(ChrominanceSizeLengths, ChrominanceSizeCodes, size);
        }

        if (size == 0)
        {
            return;
        }

        bits.Write(difference > 0 ? difference : difference + (1 << size) - 1, size);
        if (size > MarkerSize)
        {
            bits.Marker();
        }
    }

    /// <summary>Writes one coefficient event.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="lengths">The code lengths of the table, ending with the escape code.</param>
    /// <param name="codes">The code words of the table.</param>
    /// <param name="coefficient">The event.</param>
    private static void Event(Mpeg4TestBits bits, ReadOnlySpan<byte> lengths, ReadOnlySpan<uint> codes, Mpeg4TestEvent coefficient)
    {
        var kind = coefficient.Kind;
        if (kind != Mpeg4TestEventKind.Plain)
        {
            bits.Code(lengths, codes, lengths.Length - 1);
        }

        if (kind == Mpeg4TestEventKind.ThirdEscape)
        {
            bits.Flag(true);
            bits.Flag(true);
            bits.Flag(coefficient.Last);
            bits.Write(coefficient.Run, EscapeRunBits);
            bits.Marker();
            bits.Write(coefficient.Negative ? -coefficient.Level : coefficient.Level, EscapeLevelBits);
            bits.Marker();
            return;
        }

        if (kind == Mpeg4TestEventKind.ReversibleEscape)
        {
            bits.Marker();
            bits.Flag(coefficient.Last);
            bits.Write(coefficient.Run, EscapeRunBits);
            bits.Marker();
            bits.Write(coefficient.Level, ReversibleLevelBits);
            bits.Write(ReversibleEnd, ReversibleEndBits);
            bits.Flag(coefficient.Negative);
            return;
        }

        if (kind == Mpeg4TestEventKind.SecondEscape)
        {
            bits.Flag(true);
        }

        if (kind != Mpeg4TestEventKind.Plain)
        {
            bits.Flag(false);
        }

        bits.Code(lengths, codes, coefficient.Symbol);
        bits.Flag(coefficient.Negative);
    }

    /// <summary>Gets the tables of a coefficient code.</summary>
    /// <param name="table">The table number.</param>
    /// <returns>The code lengths and code words.</returns>
    private static Mpeg4TestCodeTable Tables(int table) => table switch
    {
        IntraTable => new(Mpeg4RunLevelData.IntraLengths.ToArray(), Mpeg4RunLevelData.IntraCodewords.ToArray()),
        InterTable => new(H263CoefficientCodes.Lengths.ToArray(), H263CoefficientCodes.Codewords.ToArray()),
        ReversibleIntraTable => new(Mpeg4RunLevelData.ReversibleIntraLengths.ToArray(), Mpeg4RunLevelData.ReversibleIntraCodewords.ToArray()),
        _ => new(Mpeg4RunLevelData.ReversibleInterLengths.ToArray(), Mpeg4RunLevelData.ReversibleInterCodewords.ToArray()),
    };
}
