// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.H265;

/// <summary>
/// The inverse transform of 8.6.4: columns first, then rows, with the intermediate clip and the final rounding shift of 8.6.2.
/// Both stages sum 16 bit values times 8 bit matrix entries over at most 32 terms, so 32 bit sums are exact and four outputs are
/// computed at once.
/// </summary>
internal static class H265Transform
{
    /// <summary>The shift after the first stage.</summary>
    private const int FirstShift = 7;

    /// <summary>The bits that bit depth and the second shift add up to.</summary>
    private const int ShiftTotal = 20;

    /// <summary>The value of every entry of the first row of the DCT matrix.</summary>
    private const int AverageWeight = 64;

    /// <summary>The side of the DST block.</summary>
    private const int DiscreteSineTransformSide = 4;

    /// <summary>The number of 32 bit values in a 128 bit vector, which divides every block side.</summary>
    private const int Lanes = 4;

    /// <summary>The shift that turns a column index into the index of its group of lanes.</summary>
    private const int LaneShift = 2;

    /// <summary>Transforms a block of scaled coefficients to residual samples.</summary>
    /// <param name="block">The coefficients, row after row; they are left as they were.</param>
    /// <param name="residual">Receives the residual samples, row after row; every sample of the block is written.</param>
    /// <param name="log2Size">The base 2 logarithm of the block side, from 2 to 5.</param>
    /// <param name="useSineTransform">Whether to use the DST of 4x4 intra luma blocks.</param>
    /// <param name="bitDepth">The bit depth of the component.</param>
    /// <param name="extent">The columns and rows that can hold non-zero coefficients, the last index of each.</param>
    /// <param name="scratch">A work area of at least the block's size.</param>
    internal static void Inverse(ReadOnlySpan<int> block, Span<int> residual, int log2Size, bool useSineTransform, int bitDepth, H265BlockExtent extent, Span<int> scratch)
    {
        var side = 1 << log2Size;
        if (!useSineTransform && extent.LastColumn == 0 && extent.LastRow == 0)
        {
            // Only the DC coefficient is set and every entry of the DCT's first basis function is the same, so each stage gives one value for the whole block.
            var shift = ShiftTotal - bitDepth;
            var first = Math.Clamp(((block[0] * AverageWeight) + (1 << (FirstShift - 1))) >> FirstShift, short.MinValue, short.MaxValue);
            residual[..(side * side)].Fill(((first * AverageWeight) + (1 << (shift - 1))) >> shift);
            return;
        }

        var table = useSineTransform
            ? new H265TransformTable(H265TransformMatrix.DiscreteSineTransformWide(), DiscreteSineTransformSide, 1)
            : new H265TransformTable(H265TransformMatrix.DiscreteCosineTransformWide(), H265TransformMatrix.Side, H265TransformMatrix.Side >> log2Size);
        var wide = UseWideVectors(Vector.IsHardwareAccelerated, side, Vector<int>.Count);
        Columns(block, scratch, side, table, extent, wide);
        Rows(residual, scratch, side, table, (extent.LastColumn, ShiftTotal - bitDepth), wide);
    }

    /// <summary>Tells whether a block is transformed with the widest vectors: the processor accelerates vectors and a vector fits in a row of the block.</summary>
    /// <param name="accelerated">Whether the processor accelerates vectors.</param>
    /// <param name="side">The block side.</param>
    /// <param name="lanes">The 32 bit values in the widest vector.</param>
    /// <returns>Whether the wide routines are used.</returns>
    internal static bool UseWideVectors(bool accelerated, int side, int lanes) => accelerated && side >= lanes;

    /// <summary>Transforms every row of the intermediate values, rounding and writing the residual back to the block.</summary>
    /// <param name="block">Receives the residual.</param>
    /// <param name="scratch">The intermediate values.</param>
    /// <param name="side">The block side.</param>
    /// <param name="table">The matrix.</param>
    /// <param name="scale">The last column that holds values, and the right shift that scales the result.</param>
    /// <param name="wide">Whether to use the widest vectors.</param>
    internal static void Rows(Span<int> block, ReadOnlySpan<int> scratch, int side, H265TransformTable table, (int LastColumn, int Shift) scale, bool wide)
    {
        if (wide)
        {
            RowsWide(block, scratch, side, table, scale.LastColumn, scale.Shift);
            return;
        }

        var round = Vector128.Create(1 << (scale.Shift - 1));
        for (var y = 0; y < side; y++)
        {
            for (var output = 0; output < side; output += Lanes)
            {
                var sum = Vector128<int>.Zero;
                for (var innerIndex = 0; innerIndex <= scale.LastColumn; innerIndex++)
                {
                    sum += Vector128.Create(scratch[(y * side) + innerIndex]) * Vector128.Create(table.Matrix.Slice((innerIndex * table.Step * table.RowStride) + output, Lanes));
                }

                Vector128.ShiftRightArithmetic(sum + round, scale.Shift).CopyTo(block.Slice((y * side) + output, Lanes));
            }
        }
    }

    /// <summary>Transforms every column that may hold coefficients, writing the clipped result to the work area.</summary>
    /// <param name="block">The coefficients.</param>
    /// <param name="scratch">Receives the intermediate values, row after row.</param>
    /// <param name="side">The block side.</param>
    /// <param name="table">The matrix.</param>
    /// <param name="extent">The columns and rows that can hold coefficients.</param>
    /// <param name="wide">Whether to use the widest vectors.</param>
    internal static void Columns(ReadOnlySpan<int> block, Span<int> scratch, int side, H265TransformTable table, H265BlockExtent extent, bool wide)
    {
        if (wide)
        {
            ColumnsWide(block, scratch, side, table, extent);
            return;
        }

        var round = Vector128.Create(1 << (FirstShift - 1));
        var low = Vector128.Create((int)short.MinValue);
        var high = Vector128.Create((int)short.MaxValue);
        var groups = (extent.LastColumn >> LaneShift) + 1;
        for (var output = 0; output < side; output++)
        {
            for (var group = 0; group < groups; group++)
            {
                var x = group * Lanes;
                var sum = Vector128<int>.Zero;
                for (var innerIndex = 0; innerIndex <= extent.LastRow; innerIndex++)
                {
                    sum += Vector128.Create(table.Matrix[(innerIndex * table.Step * table.RowStride) + output]) * Vector128.Create(block.Slice((innerIndex * side) + x, Lanes));
                }

                Vector128.Clamp(Vector128.ShiftRightArithmetic(sum + round, FirstShift), low, high).CopyTo(scratch.Slice((output * side) + x, Lanes));
            }
        }
    }

    /// <summary>Transforms the columns in vectors as wide as the processor has, for blocks at least that wide.</summary>
    /// <param name="block">The coefficients.</param>
    /// <param name="scratch">Receives the intermediate values, row after row.</param>
    /// <param name="side">The block side.</param>
    /// <param name="table">The matrix.</param>
    /// <param name="extent">The columns and rows that can hold coefficients.</param>
    private static void ColumnsWide(ReadOnlySpan<int> block, Span<int> scratch, int side, H265TransformTable table, H265BlockExtent extent)
    {
        var lanes = Vector<int>.Count;
        var round = new Vector<int>(1 << (FirstShift - 1));
        var low = new Vector<int>(short.MinValue);
        var high = new Vector<int>(short.MaxValue);
        var groups = (extent.LastColumn / lanes) + 1;
        for (var output = 0; output < side; output++)
        {
            for (var group = 0; group < groups; group++)
            {
                var x = group * lanes;
                var sum = Vector<int>.Zero;
                for (var innerIndex = 0; innerIndex <= extent.LastRow; innerIndex++)
                {
                    sum += new Vector<int>(table.Matrix[(innerIndex * table.Step * table.RowStride) + output]) * new Vector<int>(block.Slice((innerIndex * side) + x, lanes));
                }

                Vector.Min(Vector.Max(Vector.ShiftRightArithmetic(sum + round, FirstShift), low), high).CopyTo(scratch.Slice((output * side) + x, lanes));
            }
        }
    }

    /// <summary>Transforms the rows in vectors as wide as the processor has, for blocks at least that wide.</summary>
    /// <param name="block">Receives the residual.</param>
    /// <param name="scratch">The intermediate values.</param>
    /// <param name="side">The block side.</param>
    /// <param name="table">The matrix.</param>
    /// <param name="lastColumn">The last column that holds values.</param>
    /// <param name="shift">The right shift that scales the result.</param>
    private static void RowsWide(Span<int> block, ReadOnlySpan<int> scratch, int side, H265TransformTable table, int lastColumn, int shift)
    {
        var lanes = Vector<int>.Count;
        var round = new Vector<int>(1 << (shift - 1));
        for (var y = 0; y < side; y++)
        {
            for (var output = 0; output < side; output += lanes)
            {
                var sum = Vector<int>.Zero;
                for (var innerIndex = 0; innerIndex <= lastColumn; innerIndex++)
                {
                    sum += new Vector<int>(scratch[(y * side) + innerIndex]) * new Vector<int>(table.Matrix.Slice((innerIndex * table.Step * table.RowStride) + output, lanes));
                }

                Vector.ShiftRightArithmetic(sum + round, shift).CopyTo(block.Slice((y * side) + output, lanes));
            }
        }
    }
}
