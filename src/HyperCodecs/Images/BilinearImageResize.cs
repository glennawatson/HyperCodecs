// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Changes a packed raster's dimensions using edge-extended bilinear sampling.</summary>
internal static class BilinearImageResize
{
    /// <summary>Keeps the sample table bounded even for extremely wide images.</summary>
    private const int TileColumns = 256;

    /// <summary>Writes the resampled image using the validated raster layout.</summary>
    /// <param name="pixels">The exact source buffer.</param>
    /// <param name="source">The input dimensions.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="layout">The common sample layout.</param>
    /// <param name="destination">The exact destination buffer.</param>
    /// <param name="cancellationToken">Cancels resampling between output tiles and rows.</param>
    [SkipLocalsInit]
    internal static void Run(ReadOnlySpan<byte> pixels, ImageSize source, ImageSize size, ImageResampleLayout layout, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source == size)
        {
            pixels.CopyTo(destination);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(pixels.Overlaps(destination), true, nameof(destination));
        Span<BilinearSample> workspace = stackalloc BilinearSample[TileColumns];
        var grid = new RasterGrid(source, size, BytesPerPixel(layout), layout == ImageResampleLayout.RedGreenBlueAlpha8);
        for (var x = 0; x < size.Width;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var columns = workspace[..Math.Min(workspace.Length, size.Width - x)];
            for (var index = 0; index < columns.Length; index++)
            {
                columns[index] = BilinearSample.Locate(x + index, source.Width, size.Width);
            }

            WriteTile(pixels, destination, grid, x, columns, cancellationToken);
            x += columns.Length;
        }
    }

    /// <summary>Returns the validated tightly packed sample count for one raster.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="layout">Its packed layout.</param>
    /// <returns>The buffer length in bytes.</returns>
    internal static int ByteCount(ImageSize size, ImageResampleLayout layout)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        var bytesPerPixel = BytesPerPixel(layout);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)size.Width * size.Height, int.MaxValue / (long)bytesPerPixel, nameof(size));
        return size.Width * size.Height * bytesPerPixel;
    }

    /// <summary>Gets the byte width of a packed pixel.</summary>
    /// <param name="layout">The sample layout.</param>
    /// <returns>The byte width.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The sample layout is not defined.</exception>
    private static int BytesPerPixel(ImageResampleLayout layout)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)layout, (uint)ImageResampleLayout.PremultipliedBlueGreenRedAlpha8, nameof(layout));
        return layout == ImageResampleLayout.Gray8 ? 1 : ImageSize.PixelBytes;
    }

    /// <summary>Reuses one column map across the height of the image.</summary>
    /// <param name="pixels">The source raster.</param>
    /// <param name="destination">The output raster.</param>
    /// <param name="grid">The input and output geometry.</param>
    /// <param name="x">The first output column in this tile.</param>
    /// <param name="columns">The horizontal contributors for this tile.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteTile(ReadOnlySpan<byte> pixels, Span<byte> destination, in RasterGrid grid, int x, ReadOnlySpan<BilinearSample> columns, CancellationToken cancellationToken)
    {
        var inputStride = grid.Source.Width * grid.PixelBytes;
        var outputStride = grid.Size.Width * grid.PixelBytes;
        var firstColumn = x * grid.PixelBytes;
        var rowBytes = columns.Length * grid.PixelBytes;
        var vectorize = Vector128.IsHardwareAccelerated;
        for (var y = 0; y < grid.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vertical = BilinearSample.Locate(y, grid.Source.Height, grid.Size.Height);
            var top = pixels.Slice(vertical.First * inputStride, inputStride);
            var bottom = pixels.Slice(vertical.Second * inputStride, inputStride);
            var row = destination.Slice((y * outputStride) + firstColumn, rowBytes);
            if (grid.PixelBytes == 1)
            {
                BilinearGray.Write(top, bottom, columns, row, vertical.Weight, vectorize);
            }
            else
            {
                BilinearColor.Write(top, bottom, columns, row, vertical.Weight, grid.StraightAlpha, vectorize);
            }
        }
    }

    /// <summary>The packed raster dimensions for a resampling operation.</summary>
    /// <param name="Source">The input dimensions.</param>
    /// <param name="Size">The output dimensions.</param>
    /// <param name="PixelBytes">The distance between adjacent input or output samples.</param>
    /// <param name="StraightAlpha">Whether channels must be alpha-weighted.</param>
    private readonly record struct RasterGrid(ImageSize Source, ImageSize Size, int PixelBytes, bool StraightAlpha);
}
