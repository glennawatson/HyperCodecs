// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Maps quantisation totals to the conventional scaling of the T.81 Annex K.1 luminance example.</summary>
internal static class JpegQualityScale
{
    /// <summary>The bit count of a narrow table entry.</summary>
    private const int ByteBits = 8;

    /// <summary>The last quality whose example steps all fit in bytes without clamping.</summary>
    private const int WideThresholdQuality = 24;

    /// <summary>Gets the Annex K luminance totals from quality 100 down to 1, with steps clamped to 8 bits.</summary>
    private static ReadOnlySpan<int> NarrowSums =>
    [
        0x40, 0x56, 0x97, 0xDD, 0x124, 0x171, 0x1B9, 0x206, 0x250, 0x29B,
        0x2E0, 0x32E, 0x374, 0x3C1, 0x407, 0x455, 0x49B, 0x4E3, 0x52E, 0x576,
        0x5C5, 0x610, 0x654, 0x69C, 0x6ED, 0x742, 0x77B, 0x7CC, 0x814, 0x858,
        0x8A3, 0x8F2, 0x93A, 0x985, 0x9CD, 0xA17, 0xA61, 0xAA7, 0xAF4, 0xB3A,
        0xB88, 0xBCD, 0xC18, 0xC62, 0xCAF, 0xCFB, 0xD44, 0xD8B, 0xDD5, 0xE25,
        0xE68, 0xEAB, 0xEFB, 0xF45, 0xF8C, 0xFFC, 0x1046, 0x10B8, 0x1129, 0x116F,
        0x1208, 0x126F, 0x12DD, 0x1370, 0x13DE, 0x1478, 0x152D, 0x15C3, 0x167C, 0x1733,
        0x17ED, 0x18C9, 0x19A2, 0x1AA7, 0x1BAC, 0x1CD0, 0x1DF4, 0x1F3B, 0x208B, 0x21E8,
        0x2360, 0x2498, 0x25CF, 0x272B, 0x2878, 0x29DA, 0x2B49, 0x2CC0, 0x2E55, 0x2FD0,
        0x3110, 0x323B, 0x33AE, 0x3537, 0x36F9, 0x393F, 0x3BAD, 0x3E4A, 0x3FBB, 0x3FC0,
    ];

    /// <summary>Gets the totals from quality 24 down to 1 for 16-bit entries, including the shared boundary.</summary>
    private static ReadOnlySpan<int> WideSums =>
    [
        0x1DF4, 0x1F48, 0x20B2, 0x2246, 0x2412, 0x25E4, 0x27E1, 0x2A5B, 0x2CF1, 0x2FF7,
        0x336E, 0x3750, 0x3BF0, 0x416C, 0x4808, 0x4FF7, 0x5A10, 0x66DE, 0x77FF, 0x9010,
        0xB422, 0xF005, 0x16828, 0x2D050,
    ];

    /// <summary>Finds the closest reference sum, using the lower quality on a tie.</summary>
    /// <param name="total">The sum of the positive quantisation entries.</param>
    /// <param name="wide">Whether the entries are sixteen bits.</param>
    /// <returns>The nearest quality on a scale of 1 to 100.</returns>
    internal static int ClosestQuality(int total, bool wide) => wide && total > WideSums[0]
        ? WideThresholdQuality - NearestIndex(WideSums, total)
        : JpegEncoderTables.MaximumQuality - NearestIndex(NarrowSums, total);

    /// <summary>Sums a complete table directly from its zigzag wire order, rejecting zero entries.</summary>
    /// <param name="entries">The raw table bytes, or an empty span for a missing table.</param>
    /// <returns>The sum, or zero when the table is absent or contains zero entries.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Sum(ReadOnlySpan<byte> entries) => Sum(entries, Vector128.IsHardwareAccelerated);

    /// <summary>Sums a table with the selected accumulator without changing wire order or zero validation.</summary>
    /// <param name="entries">The raw quantization table bytes.</param>
    /// <param name="vectorized">Whether to accumulate multiple entries at a time.</param>
    /// <returns>The sum, or zero for an invalid table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Sum(ReadOnlySpan<byte> entries, bool vectorized) => entries.Length switch
    {
        JpegDiscreteCosineTransformOrder.Coefficients => entries.Contains((byte)0) ? 0 : SumBytes(entries, vectorized),
        JpegDiscreteCosineTransformOrder.Coefficients * sizeof(ushort) => MemoryMarshal.Cast<byte, ushort>(entries).Contains((ushort)0) ? 0 : SumWords(entries, vectorized),
        _ => 0,
    };

    /// <summary>Finds the index with the smallest distance from a reference total.</summary>
    /// <param name="reference">The increasing reference totals.</param>
    /// <param name="total">The table total.</param>
    /// <returns>The index of the closest reference total.</returns>
    private static int NearestIndex(ReadOnlySpan<int> reference, int total)
    {
        var index = reference.BinarySearch(total);
        if (index >= 0)
        {
            return index;
        }

        var upper = ~index;
        if (upper == reference.Length)
        {
            return upper - 1;
        }

        // A valid table has 64 positive entries, so its total cannot fall below the first reference.
        return total - reference[upper - 1] < reference[upper] - total ? upper - 1 : upper;
    }

    /// <summary>Sums the eight-bit entries with unsigned widening.</summary>
    /// <param name="source">The complete 64-entry byte table.</param>
    /// <param name="vectorized">Whether to accumulate multiple entries at a time.</param>
    /// <returns>The total of its entries.</returns>
    private static int SumBytes(ReadOnlySpan<byte> source, bool vectorized)
    {
        if (vectorized)
        {
            var sum = Vector128<ushort>.Zero;
            for (var offset = 0; offset < source.Length; offset += Vector128<byte>.Count)
            {
                sum += Widen(Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)offset));
            }

            return Vector128.Sum(sum);
        }

        var total = 0;
        foreach (var entry in source)
        {
            total += entry;
        }

        return total;
    }

    /// <summary>Sums big-endian words by accumulating their byte positions independently.</summary>
    /// <param name="source">The complete 64-entry word table.</param>
    /// <param name="vectorized">Whether to accumulate multiple entries at a time.</param>
    /// <returns>The total of its entries.</returns>
    private static int SumWords(ReadOnlySpan<byte> source, bool vectorized)
    {
        if (vectorized)
        {
            var high = Vector128<ushort>.Zero;
            var low = Vector128<ushort>.Zero;
            var width = Vector128<byte>.Count;
            for (var offset = 0; offset < source.Length; offset += width + width)
            {
                ref var start = ref MemoryMarshal.GetReference(source);
                var first = Vector128.LoadUnsafe(ref start, (nuint)offset);
                var second = Vector128.LoadUnsafe(ref start, (nuint)(offset + width));
                VectorUnzip.SeparateBytes(first, second, out var highBytes, out var lowBytes);
                high += Widen(highBytes);
                low += Widen(lowBytes);
            }

            return (Vector128.Sum(high) << ByteBits) + Vector128.Sum(low);
        }

        var total = 0;
        for (var offset = 0; offset < source.Length; offset += sizeof(ushort))
        {
            total += BinaryPrimitives.ReadUInt16BigEndian(source[offset..]);
        }

        return total;
    }

    /// <summary>Widens both halves of a byte vector before adding the entries.</summary>
    /// <param name="samples">The input table bytes.</param>
    /// <returns>The pairwise sums without byte overflow.</returns>
    private static Vector128<ushort> Widen(Vector128<byte> samples) => Vector128.WidenLower(samples) + Vector128.WidenUpper(samples);
}
