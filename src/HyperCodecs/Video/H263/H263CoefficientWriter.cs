// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Video.H263;

/// <summary>Writes H.263 transform blocks in their selected scan order.</summary>
internal static class H263CoefficientWriter
{
    /// <summary>The width of the intra constant value and escaped coefficient level fields.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits used for the run in an escaped event.</summary>
    private const int RunBits = 6;

    /// <summary>The intra constant value represented by the special wire byte 255.</summary>
    private const int Midpoint = 1 << (ByteBits - 1);

    /// <summary>The signalled width of the Annex T extended level field.</summary>
    private const int ExtendedLevelBits = 11;

    /// <summary>Writes an intra block and any nonzero nonconstant coefficients.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="block">Natural-order quantized coefficients.</param>
    /// <param name="last">The final nonzero zigzag index, or zero when only the constant value is present.</param>
    internal static void WriteIntra(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<int> block, int last)
    {
        var constant = block[0] == Midpoint ? byte.MaxValue : (uint)block[0];
        writer.Write(constant, ByteBits);
        WriteEvents(ref writer, block, 1, last);
    }

    /// <summary>Writes the run and level events for the coded part of a block.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="block">Natural-order quantized coefficients.</param>
    /// <param name="start">The first position available to coded runs in zigzag order.</param>
    /// <param name="last">The final nonzero zigzag index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteEvents(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<int> block, int start, int last) =>
        WriteEventsCore(ref writer, block, JpegDiscreteCosineTransformOrder.Zigzag, start, last, usesIntraTable: false);

    /// <summary>Writes an inter block using the shorter distinguishable table when Annex S is enabled.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="block">Natural-order quantized coefficients.</param>
    /// <param name="last">The final nonzero position in zigzag order.</param>
    /// <param name="alternativeInterCodes">Whether to consider Table I.2 for this inter block.</param>
    internal static void WriteInter(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<int> block, int last, bool alternativeInterCodes)
    {
        var usesIntraTable = alternativeInterCodes && last > 0 && H263AlternativeInterCodes.IsShorter(block, last);
        WriteEventsCore(ref writer, block, JpegDiscreteCosineTransformOrder.Zigzag, 0, last, usesIntraTable);
    }

    /// <summary>Writes coded Annex I residuals, including the constant coefficient when nonzero.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="block">Natural-order quantized residuals.</param>
    /// <param name="scan">The scan order for the selected coefficient predictor.</param>
    /// <param name="last">The final nonzero position in scan order.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteAdvancedIntra(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<int> block, scoped ReadOnlySpan<byte> scan, int last) =>
        WriteEventsCore(ref writer, block, scan, 0, last, usesIntraTable: true);

    /// <summary>Counts the bits of an assigned code or its ordinary or extended escape.</summary>
    /// <param name="packed">The packed code with its metadata, or zero for an escape.</param>
    /// <param name="level">The signed nonzero coefficient level.</param>
    /// <returns>The exact wire length of the event.</returns>
    internal static int EventBitCount(uint packed, int level)
    {
        const int EscapePrefixBits = 7;
        const int OrdinaryEscapeBits = EscapePrefixBits + 1 + RunBits + ByteBits;
        return packed != 0
            ? H263CoefficientCodes.SignedLength(packed)
            : OrdinaryEscapeBits + (Math.Abs(level) > sbyte.MaxValue ? ExtendedLevelBits : 0);
    }

    /// <summary>Writes all nonzero events in a block.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="block">Natural-order quantized levels.</param>
    /// <param name="scan">The scan order.</param>
    /// <param name="start">The first position available to coded runs in scan order.</param>
    /// <param name="last">The final nonzero position in scan order.</param>
    /// <param name="usesIntraTable">Whether the codes come from Table I.2.</param>
    private static void WriteEventsCore(scoped ref MostSignificantBitWriter writer, scoped ReadOnlySpan<int> block, scoped ReadOnlySpan<byte> scan, int start, int last, bool usesIntraTable)
    {
        var run = 0;
        for (var index = start; index <= last; index++)
        {
            var level = block[scan[index]];
            if (level == 0)
            {
                run++;
                continue;
            }

            WriteEvent(ref writer, run, level, index == last, usesIntraTable);
            run = 0;
        }
    }

    /// <summary>Writes the shortest assigned code, or the fixed-width escape for the event.</summary>
    /// <param name="writer">The picture bit writer.</param>
    /// <param name="run">The zero coefficients before the event.</param>
    /// <param name="level">The signed nonzero quantized value.</param>
    /// <param name="last">Whether this is the last event in the block.</param>
    /// <param name="usesIntraTable">Whether the code comes from Table I.2.</param>
    private static void WriteEvent(scoped ref MostSignificantBitWriter writer, int run, int level, bool last, bool usesIntraTable)
    {
        var packed = H263Coefficients.FindCode(run, level, last, usesIntraTable);
        if (packed != 0)
        {
            writer.Write(((uint)(ushort)packed << 1) | (level < 0 ? 1U : 0U), H263CoefficientCodes.SignedLength(packed));
            return;
        }

        writer.Write(H263CoefficientCodes.Codewords[H263CoefficientCodes.Escape], H263CoefficientCodes.Lengths[H263CoefficientCodes.Escape]);
        writer.Write(last ? 1U : 0U, 1);
        writer.Write((uint)run, RunBits);
        if (Math.Abs(level) > sbyte.MaxValue)
        {
            writer.Write(H263ModifiedQuantization.ExtendedLevelMarker, ByteBits);
            H263ModifiedQuantization.WriteExtendedLevel(ref writer, level);
            return;
        }

        writer.Write(unchecked((byte)level), ByteBits);
    }
}
