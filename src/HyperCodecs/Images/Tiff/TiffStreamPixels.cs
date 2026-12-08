// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Decodes one strip or tile at a time from a seekable TIFF source.</summary>
internal static class TiffStreamPixels
{
    /// <summary>Writes all the segment rectangles into the caller's packed raster.</summary>
    /// <param name="directory">The TIFF directory and input source.</param>
    /// <param name="layout">The page's validated streaming layout.</param>
    /// <param name="destination">Space for the packed red-green-blue-alpha raster.</param>
    /// <param name="cancellationToken">Cancels segment reads and decoding.</param>
    /// <returns>The pending decode.</returns>
    /// <exception cref="InvalidDataException">The segment geometry exceeds a managed buffer.</exception>
    internal static async ValueTask DecodeAsync(
        TiffStreamDirectory directory,
        TiffStreamLayout layout,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        var width = layout.Grid.Width;
        var height = layout.Grid.Height;
        var channels = layout.Samples.Channels;
        if (width > int.MaxValue / height / channels)
        {
            throw new InvalidDataException("TIFF segment dimensions exceed a managed buffer.");
        }

        var decoded = ArrayPool<byte>.Shared.Rent(width * height * channels);
        try
        {
            using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(layout.Compression));
            var buffers = new DecodeBuffers(decoded, destination, new(directory.Scratch, zlib));
            for (var index = 0; index < layout.Grid.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await DecodeSegmentAsync(directory, layout, index, buffers, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(decoded);
        }
    }

    /// <summary>Reads the segment's offset and byte count, decodes its bytes and writes its visible rows.</summary>
    /// <param name="directory">The TIFF directory and input source.</param>
    /// <param name="layout">The page layout.</param>
    /// <param name="index">The strip or tile index.</param>
    /// <param name="buffers">The reusable sample, destination and field buffers.</param>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>The pending segment operation.</returns>
    private static async ValueTask DecodeSegmentAsync(
        TiffStreamDirectory directory,
        TiffStreamLayout layout,
        int index,
        DecodeBuffers buffers,
        CancellationToken cancellationToken)
    {
        var grid = layout.Grid;
        var x = (index % grid.Columns) * grid.Width;
        var y = (index / grid.Columns) * grid.Height;
        var visibleHeight = Math.Min(layout.Size.Height - y, grid.Height);
        var rows = grid.Tiled ? grid.Height : visibleHeight;
        var inputStride = grid.Width * layout.Samples.Channels;
        var samples = buffers.Decoded[..(inputStride * rows)];
        var format = new TiffSegmentFormat(layout.Compression, grid.Width, rows, false, 0, 0);
        await TiffStreamSegmentReader.ReadAsync(buffers.Reader, directory, grid, index, format, samples, cancellationToken).ConfigureAwait(false);
        var visibleWidth = Math.Min(layout.Size.Width - x, grid.Width);
        WriteRows(in layout, new(x, y, visibleWidth, visibleHeight), inputStride, samples.Span, buffers.Destination.Span, cancellationToken);
    }

    /// <summary>Applies the predictor and writes only the visible part of each segment row.</summary>
    /// <param name="layout">The page layout.</param>
    /// <param name="region">The visible destination rectangle.</param>
    /// <param name="inputStride">The stored, possibly padded row stride.</param>
    /// <param name="samples">The reusable decoded sample buffer.</param>
    /// <param name="destination">The packed red-green-blue-alpha raster.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    private static void WriteRows(
        in TiffStreamLayout layout,
        SegmentRegion region,
        int inputStride,
        Span<byte> samples,
        Span<byte> destination,
        CancellationToken cancellationToken)
    {
        var channels = layout.Samples.Channels;
        var outputStride = layout.Size.Width * ImageSize.PixelBytes;
        var outputOffset = (region.Y * outputStride) + (region.X * ImageSize.PixelBytes);
        var visibleBytes = region.Width * channels;
        for (var y = 0; y < region.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = samples.Slice(y * inputStride, visibleBytes);
            if (layout.HorizontalPrediction)
            {
                TiffPredictor.ReverseBytes(row, channels);
            }

            TiffStreamColor.ToRedGreenBlueAlpha(row, destination.Slice(outputOffset, region.Width * ImageSize.PixelBytes), layout.Samples);
            outputOffset += outputStride;
        }
    }

    /// <summary>The active buffers reused while streaming the page.</summary>
    /// <param name="Decoded">Decoded samples of the active segment.</param>
    /// <param name="Destination">The caller's red-green-blue-alpha raster.</param>
    /// <param name="Reader">The segment input state.</param>
    private readonly record struct DecodeBuffers(Memory<byte> Decoded, Memory<byte> Destination, TiffStreamSegmentReader Reader);

    /// <summary>The destination rectangle, excluding edge padding.</summary>
    /// <param name="X">The left edge.</param>
    /// <param name="Y">The top edge.</param>
    /// <param name="Width">Visible columns.</param>
    /// <param name="Height">Visible rows.</param>
    private readonly record struct SegmentRegion(int X, int Y, int Width, int Height);
}
