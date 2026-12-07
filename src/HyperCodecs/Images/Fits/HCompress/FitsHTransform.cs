// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Applies the reversible integer transform in section 2 of White's HCOMPRESS paper.</summary>
internal static class FitsHTransform
{
    /// <summary>The shift converting the four unscaled sums at the finest level into pixels.</summary>
    private const int FinestInverseShift = 2;

    /// <summary>Transforms native sample values into their dyadic coefficient quadrants.</summary>
    /// <param name="values">The sample plane, replaced by its transform.</param>
    /// <param name="scratch">An equally large reusable work plane.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="token">Cancels between transform rows.</param>
    internal static void Forward(Span<long> values, Span<long> scratch, ImageSize size, CancellationToken token)
    {
        Span<ImageSize> levels = stackalloc ImageSize[FitsHCompressGeometry.MaximumLevels];
        var count = FitsHCompressGeometry.Levels(size, levels);
        for (var level = 0; level < count; level++)
        {
            ForwardLevel(values, scratch, new(levels[level], size.Width, level), token);
            CopyLevel(scratch, values, levels[level], size.Width);
        }
    }

    /// <summary>Reconstructs the tile's sample plane, replacing its dyadic coefficients.</summary>
    /// <param name="values">The signed coefficient plane.</param>
    /// <param name="scratch">The reusable work plane.</param>
    /// <param name="size">The tile dimensions.</param>
    /// <param name="quantized">Whether to align the reconstructed quantized coefficients at each level.</param>
    /// <param name="token">Cancels between transform rows.</param>
    internal static void Inverse(Span<long> values, Span<long> scratch, ImageSize size, bool quantized, CancellationToken token)
    {
        Span<ImageSize> levels = stackalloc ImageSize[FitsHCompressGeometry.MaximumLevels];
        var count = FitsHCompressGeometry.Levels(size, levels);
        for (var level = count - 1; level >= 0; level--)
        {
            InverseLevel(values, scratch, new(levels[level], size.Width, level), quantized, token);
            CopyLevel(scratch, values, levels[level], size.Width);
        }
    }

    /// <summary>Splits one transform level into the low, horizontal, vertical and diagonal bands.</summary>
    /// <param name="source">The spatial samples at this level.</param>
    /// <param name="target">The four output quadrants.</param>
    /// <param name="level">The active extent, full stride, and level number.</param>
    /// <param name="token">Cancels processing between rows.</param>
    private static void ForwardLevel(ReadOnlySpan<long> source, Span<long> target, Level level, CancellationToken token)
    {
        var (width, height) = level.Size;
        var lowWidth = FitsHCompressGeometry.Half(width);
        var lowHeight = FitsHCompressGeometry.Half(height);
        var stride = level.Stride;
        for (var y = 0; y < lowHeight; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = y + y;
            var upper = source.Slice(row * stride, width);
            var lower = source.Slice(Math.Min(row + 1, height - 1) * stride, width);
            var low = target.Slice(y * stride, width);
            var vertical = row + 1 < height ? target.Slice((y + lowHeight) * stride, width) : [];
            ForwardPairRow(upper, lower, low, vertical, new(lowWidth, 1L << level.Index, level.Index == 0 ? 0 : 1, false));
        }
    }

    /// <summary>Combines adjacent columns, duplicating the outer sample at odd edges.</summary>
    /// <param name="upper">The first spatial row.</param>
    /// <param name="lower">The next spatial row, or the same row at the lower edge.</param>
    /// <param name="low">Output for the low and horizontal coefficients.</param>
    /// <param name="vertical">Output for the vertical and diagonal coefficients, or empty at the lower edge.</param>
    /// <param name="row">The low-band width, coefficient unit, and scale shift.</param>
    private static void ForwardPairRow(ReadOnlySpan<long> upper, ReadOnlySpan<long> lower, Span<long> low, Span<long> vertical, RowTransform row)
    {
        var pairs = upper.Length / sizeof(short);
        for (var x = 0; x < pairs; x++)
        {
            var column = x + x;
            var even = Combine(upper[column], lower[column]);
            var odd = Combine(upper[column + 1], lower[column + 1]);
            low[x] = Round((even.Sum + odd.Sum) >> row.Shift, row.Unit << FinestInverseShift);
            low[x + row.LowWidth] = Round((odd.Sum - even.Sum) >> row.Shift, row.Unit << 1);
            if (vertical.IsEmpty)
            {
                continue;
            }

            vertical[x] = Round((even.Difference + odd.Difference) >> row.Shift, row.Unit << 1);
            vertical[x + row.LowWidth] = Round((odd.Difference - even.Difference) >> row.Shift, row.Unit);
        }

        if (row.LowWidth == pairs)
        {
            return;
        }

        var last = Combine(upper[^1], lower[^1]);
        low[pairs] = Round((last.Sum << 1) >> row.Shift, row.Unit << FinestInverseShift);
        if (!vertical.IsEmpty)
        {
            vertical[pairs] = Round((last.Difference << 1) >> row.Shift, row.Unit << 1);
        }
    }

    /// <summary>Joins the four coefficient bands back into adjacent spatial samples.</summary>
    /// <param name="source">The four input quadrants.</param>
    /// <param name="target">The reconstructed samples at this level.</param>
    /// <param name="level">The active extent, full stride, and level number.</param>
    /// <param name="quantized">Whether the coefficient alignment was lost through quantization.</param>
    /// <param name="token">Cancels processing between rows.</param>
    private static void InverseLevel(ReadOnlySpan<long> source, Span<long> target, Level level, bool quantized, CancellationToken token)
    {
        var (width, height) = level.Size;
        var lowWidth = FitsHCompressGeometry.Half(width);
        var lowHeight = FitsHCompressGeometry.Half(height);
        var stride = level.Stride;
        for (var y = 0; y < lowHeight; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = y + y;
            var low = source.Slice(y * stride, width);
            var vertical = row + 1 < height ? source.Slice((y + lowHeight) * stride, width) : [];
            var upper = target.Slice(row * stride, width);
            var lower = vertical.IsEmpty ? [] : target.Slice((row + 1) * stride, width);
            InversePairRow(low, vertical, upper, lower, new(lowWidth, 1L << level.Index, level.Index == 0 ? FinestInverseShift : 1, quantized));
        }
    }

    /// <summary>Reconstructs paired columns and the single odd-edge column.</summary>
    /// <param name="low">The low-band and horizontal coefficients.</param>
    /// <param name="vertical">The vertical and diagonal coefficients, or empty at the lower edge.</param>
    /// <param name="upper">The first output row.</param>
    /// <param name="lower">The second output row, or empty at the lower edge.</param>
    /// <param name="row">The low-band width, coefficient unit and inverse shift.</param>
    private static void InversePairRow(ReadOnlySpan<long> low, ReadOnlySpan<long> vertical, Span<long> upper, Span<long> lower, RowTransform row)
    {
        var pairs = upper.Length / sizeof(short);
        for (var x = 0; x < pairs; x++)
        {
            var verticalDetail = vertical.IsEmpty ? 0 : vertical[x];
            var diagonal = vertical.IsEmpty ? 0 : vertical[x + row.LowWidth];
            var samples = Reconstruct(low[x], low[x + row.LowWidth], verticalDetail, diagonal, row);
            var column = x + x;
            upper[column] = samples.UpperLeft;
            upper[column + 1] = samples.UpperRight;
            if (lower.IsEmpty)
            {
                continue;
            }

            lower[column] = samples.LowerLeft;
            lower[column + 1] = samples.LowerRight;
        }

        if (row.LowWidth == pairs)
        {
            return;
        }

        var last = Reconstruct(low[pairs], 0, vertical.IsEmpty ? 0 : vertical[pairs], 0, row);
        upper[^1] = last.UpperLeft;
        if (!lower.IsEmpty)
        {
            lower[^1] = last.LowerLeft;
        }
    }

    /// <summary>Recovers the omitted parity bits before applying the inverse of the four sums.</summary>
    /// <param name="low">The low-frequency coefficient.</param>
    /// <param name="horizontal">The horizontal difference.</param>
    /// <param name="vertical">The vertical difference.</param>
    /// <param name="diagonal">The alternating diagonal difference.</param>
    /// <param name="row">The coefficient unit and output shift.</param>
    /// <returns>The reconstructed samples in raster order.</returns>
    private static Quad Reconstruct(long low, long horizontal, long vertical, long diagonal, RowTransform row)
    {
        var unit = row.Unit;
        var middle = unit << 1;
        var period = unit << FinestInverseShift;
        if (row.Quantized)
        {
            low = Align(low, period);
            horizontal = Align(horizontal, middle);
            vertical = Align(vertical, middle);
            diagonal = Align(diagonal, unit);
        }

        var parity = diagonal & unit;
        horizontal += horizontal < 0 ? parity : -parity;
        vertical += vertical < 0 ? parity : -parity;

        // The upper-left result is an integer (and has the previous level's alignment).
        var offset = unchecked(horizontal + vertical - diagonal - low) & (period - 1);
        if (offset > middle || (offset == middle && low > 0))
        {
            offset -= period;
        }

        low = checked(low + offset);
        return new(
            checked(low - horizontal - vertical + diagonal) >> row.Shift,
            checked(low + horizontal - vertical - diagonal) >> row.Shift,
            checked(low - horizontal + vertical - diagonal) >> row.Shift,
            checked(low + horizontal + vertical + diagonal) >> row.Shift);
    }

    /// <summary>Rounds a coefficient to a signed multiple of its dyadic unit.</summary>
    /// <param name="value">The exact coefficient.</param>
    /// <param name="unit">The power-of-two multiple.</param>
    /// <returns>The nearest multiple, with ties away from zero.</returns>
    private static long Round(long value, long unit) => value >= 0
        ? (value + (unit >> 1)) & -unit
        : -((-value + (unit >> 1)) & -unit);

    /// <summary>Restores the dyadic alignment after multiplying untrusted quantized coefficients.</summary>
    /// <param name="value">The dequantized coefficient.</param>
    /// <param name="unit">The power-of-two alignment.</param>
    /// <returns>The nearest representable aligned coefficient.</returns>
    private static long Align(long value, long unit)
    {
        var magnitude = checked(Math.Abs(value) + (unit >> 1)) & -unit;
        return value < 0 ? -magnitude : magnitude;
    }

    /// <summary>Computes one vertical sum and difference for the separable transform.</summary>
    /// <param name="upper">The upper sample.</param>
    /// <param name="lower">The lower sample.</param>
    /// <returns>The sum and lower-minus-upper difference.</returns>
    private static VerticalPair Combine(long upper, long lower) => new(upper + lower, lower - upper);

    /// <summary>Copies only the active top-left rectangle back to the coefficient plane.</summary>
    /// <param name="source">The transformed work plane.</param>
    /// <param name="target">The full coefficient plane.</param>
    /// <param name="size">The active rectangle.</param>
    /// <param name="stride">The full raster's row stride.</param>
    private static void CopyLevel(ReadOnlySpan<long> source, Span<long> target, ImageSize size, int stride)
    {
        for (var y = 0; y < size.Height; y++)
        {
            var row = y * stride;
            source.Slice(row, size.Width).CopyTo(target[row..]);
        }
    }

    /// <summary>The active rectangle and coefficient level.</summary>
    /// <param name="Size">The current width and height.</param>
    /// <param name="Stride">The full raster row stride.</param>
    /// <param name="Index">The dyadic level, starting with zero at pixel resolution.</param>
    private readonly record struct Level(ImageSize Size, int Stride, int Index);

    /// <summary>The coefficients' scale and horizontal partition for one row pair.</summary>
    /// <param name="LowWidth">The width of the low-frequency half.</param>
    /// <param name="Unit">The smallest coefficient unit at this level.</param>
    /// <param name="Shift">The scale shift for this direction of the transform.</param>
    /// <param name="Quantized">Whether inverse coefficients need to be aligned first.</param>
    private readonly record struct RowTransform(int LowWidth, long Unit, int Shift, bool Quantized);

    /// <summary>A vertical sum and difference.</summary>
    /// <param name="Sum">The sum of a pair.</param>
    /// <param name="Difference">The bottom value minus the top value.</param>
    private readonly record struct VerticalPair(long Sum, long Difference);

    /// <summary>The pixel order of a reconstructed two-by-two block.</summary>
    /// <param name="UpperLeft">The first sample in the upper row.</param>
    /// <param name="UpperRight">The second sample in the upper row.</param>
    /// <param name="LowerLeft">The first sample in the lower row.</param>
    /// <param name="LowerRight">The second sample in the lower row.</param>
    private readonly record struct Quad(long UpperLeft, long UpperRight, long LowerLeft, long LowerRight);
}
