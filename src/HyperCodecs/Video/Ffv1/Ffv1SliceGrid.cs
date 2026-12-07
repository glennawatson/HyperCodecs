// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Partitions a frame into independently coded rectangles under RFC 9043 sections 4.6 and 5.</summary>
/// <param name="Columns">The number of slices across the frame.</param>
/// <param name="Rows">The number of slices down the frame.</param>
internal readonly record struct Ffv1SliceGrid(int Columns, int Rows)
{
    /// <summary>The maximum accepted width or height in samples.</summary>
    internal const int MaximumDimension = 8192;

    /// <summary>The maximum number of samples across one slice or row of prediction scratch.</summary>
    internal const int MaximumSliceEdge = 512;

    /// <summary>The edge limit for high-precision slices, whose residuals take more coding decisions.</summary>
    internal const int MaximumWideSliceEdge = 384;

    /// <summary>The frame area above which the standard requires at least four slices.</summary>
    private const int CifArea = 101_376;

    /// <summary>The minimum number of slices above the CIF area.</summary>
    private const int MinimumLargeSlices = 4;

    /// <summary>The preferred split in each direction for pictures above the CIF area.</summary>
    private const int LargeAxisSplit = 2;

    /// <summary>Ensures that plane lengths and slice footers fit in the selected profile.</summary>
    /// <param name="format">The frame dimensions and plane arrangement.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension or pixel format is unsupported.</exception>
    internal static void ValidateFormat(Ffv1Format format)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(format.Width, nameof(format));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(format.Width, MaximumDimension, nameof(format));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(format.Height, nameof(format));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(format.Height, MaximumDimension, nameof(format));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)format.PixelFormat, (uint)Ffv1PixelFormat.Gray16, nameof(format));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)format.Coding, (uint)Ffv1Coding.GolombRice, nameof(format));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(format.BitsPerSample, Ffv1WideSamples.MaximumBits, nameof(format));
        if (format.PixelFormat == Ffv1PixelFormat.Gray16)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(format.BitsPerSample, VideoFrame.ByteSampleBits, nameof(format));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(format.BitsPerSample, VideoFrame.ByteSampleBits, nameof(format));
        if (format.PixelFormat == Ffv1PixelFormat.Gray8 || format.Coding == Ffv1Coding.GolombRice)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(format.BitsPerSample, VideoFrame.ByteSampleBits, nameof(format));
        }
    }

    /// <summary>Chooses a grid with a worst-case coded slice size below the 24-bit length limit.</summary>
    /// <param name="format">The validated frame format.</param>
    /// <returns>The slice raster advertised in the Configuration Record.</returns>
    internal static Ffv1SliceGrid Create(Ffv1Format format)
    {
        // At most three planes use 18 decisions per byte sample or 34 per wide sample. A decision emits at most one byte.
        var edge = format.BitsPerSample == VideoFrame.ByteSampleBits ? MaximumSliceEdge : MaximumWideSliceEdge;
        var columns = ((format.Width - 1) / edge) + 1;
        var rows = ((format.Height - 1) / edge) + 1;
        return format.Width * format.Height <= CifArea || columns * rows >= MinimumLargeSlices ? new(columns, rows) : new(Math.Max(LargeAxisSplit, columns), Math.Max(LargeAxisSplit, rows));
    }

    /// <summary>Derives one slice's coordinates by flooring the exact grid fractions.</summary>
    /// <param name="format">The frame dimensions.</param>
    /// <param name="column">The horizontal slice index.</param>
    /// <param name="row">The vertical slice index.</param>
    /// <returns>The slice coordinates in the header grid and in pixels.</returns>
    internal Ffv1Slice GetSlice(Ffv1Format format, int column, int row)
    {
        var x = (column * format.Width) / Columns;
        var y = (row * format.Height) / Rows;
        return new(column, row, x, y, (((column + 1) * format.Width) / Columns) - x, (((row + 1) * format.Height) / Rows) - y);
    }
}
