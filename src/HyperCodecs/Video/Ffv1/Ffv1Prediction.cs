// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Computes 8-bit median-predicted residuals under RFC 9043 sections 3.1, 3.3 and 3.8.</summary>
internal static class Ffv1Prediction
{
    /// <summary>The spacing of the quantization tables.</summary>
    private const int TableWidth = Ffv1RangeStates.StateCount;

    /// <summary>The offset of the diagonal-to-top gradient table.</summary>
    private const int DiagonalToTop = TableWidth;

    /// <summary>The offset of the top-to-top-right gradient table.</summary>
    private const int TopToRight = 2 * TableWidth;

    /// <summary>The offset of the second-left-to-left gradient table.</summary>
    private const int FarLeftToLeft = 3 * TableWidth;

    /// <summary>The offset of the second-top-to-top gradient table.</summary>
    private const int FarTopToTop = 4 * TableWidth;

    /// <summary>Returns the RFC 9043 §3.3 median prediction from three neighbouring samples.</summary>
    /// <param name="left">The preceding sample in the row.</param>
    /// <param name="top">The sample directly above.</param>
    /// <param name="diagonal">The sample at the upper left.</param>
    /// <returns>The predicted sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Median(int left, int top, int diagonal) =>
        left + top - Math.Clamp(diagonal, Math.Min(left, top), Math.Max(left, top));

    /// <summary>Looks up the five wrapped gradients in the RFC 9043 §3.5 context equation.</summary>
    /// <param name="tables">The set's five tables.</param>
    /// <param name="left">The preceding sample in the row.</param>
    /// <param name="diagonal">The sample at the upper left.</param>
    /// <param name="top">The sample directly above.</param>
    /// <param name="right">The next sample of the preceding row.</param>
    /// <param name="farLeft">The sample two positions to the left.</param>
    /// <param name="farTop">The sample two rows above.</param>
    /// <returns>The signed context number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Context(int[] tables, int left, int diagonal, int top, int right, int farLeft, int farTop) =>
        tables[(byte)(left - diagonal)]
        + tables[DiagonalToTop + (byte)(diagonal - top)]
        + tables[TopToRight + (byte)(top - right)]
        + tables[FarLeftToLeft + (byte)(farLeft - left)]
        + tables[FarTopToTop + (byte)(farTop - top)];

    /// <summary>Subtracts the left predictor when the two rows above the slice are zero.</summary>
    /// <param name="current">The first slice row.</param>
    /// <param name="residuals">The wrapped differences.</param>
    /// <param name="vectorize">Whether to use the vector implementation.</param>
    internal static void SubtractFirstRow(ReadOnlySpan<byte> current, Span<byte> residuals, bool vectorize)
    {
        var column = 1;
        residuals[0] = current[0];
        if (vectorize)
        {
            var width = Vector128<byte>.Count;
            for (; column <= current.Length - width; column += width)
            {
                var value = Vector128.Create(current[column..]);
                var left = Vector128.Create(current[(column - 1)..]);
                (value - left).CopyTo(residuals[column..]);
            }
        }

        for (; column < current.Length; column++)
        {
            residuals[column] = (byte)(current[column] - current[column - 1]);
        }
    }

    /// <summary>Forms wrapped differences from the left and upper samples in the same slice.</summary>
    /// <param name="current">One slice row.</param>
    /// <param name="above">The preceding row of the same slice.</param>
    /// <param name="residuals">The output row of signed differences stored as bytes.</param>
    /// <param name="vectorize">Whether the hardware supports the vector implementation.</param>
    internal static void Subtract(ReadOnlySpan<byte> current, ReadOnlySpan<byte> above, Span<byte> residuals, bool vectorize)
    {
        // The first left sample equals the first top sample by the shifted left border rule.
        residuals[0] = (byte)(current[0] - above[0]);
        var column = vectorize ? SubtractVectors(current, above, residuals) : 1;
        for (; column < current.Length; column++)
        {
            var left = current[column - 1];
            var top = above[column];
            residuals[column] = (byte)(current[column] - Median(left, top, above[column - 1]));
        }
    }

    /// <summary>Subtracts the median prediction for each full vector of nonborder samples.</summary>
    /// <param name="current">One slice row.</param>
    /// <param name="above">The preceding slice row.</param>
    /// <param name="residuals">The output row of signed differences stored as bytes.</param>
    /// <returns>The first column not processed by a complete vector.</returns>
    private static int SubtractVectors(ReadOnlySpan<byte> current, ReadOnlySpan<byte> above, Span<byte> residuals)
    {
        var column = 1;
        var last = current.Length - Vector128<byte>.Count;
        for (; column <= last; column += Vector128<byte>.Count)
        {
            var source = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(current), (nuint)column);
            var left = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(current), (nuint)(column - 1));
            var top = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(above), (nuint)column);
            var diagonal = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(above), (nuint)(column - 1));

            // Median(left, top, left + top - diagonal) equals left + top - median(left, top, diagonal).
            var clampedDiagonal = Vector128.Max(Vector128.Min(diagonal, Vector128.Max(left, top)), Vector128.Min(left, top));
            (source - left - top + clampedDiagonal).StoreUnsafe(ref MemoryMarshal.GetReference(residuals), (nuint)column);
        }

        return column;
    }
}
