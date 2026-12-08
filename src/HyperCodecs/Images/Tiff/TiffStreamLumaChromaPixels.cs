// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Streams TIFF luma-chroma segments into the same reconstruction layout as the memory decoder.</summary>
internal static class TiffStreamLumaChromaPixels
{
    /// <summary>Reads and converts one page without keeping the encoded file in memory.</summary>
    /// <param name="directory">The seekable file at the selected page.</param>
    /// <param name="size">The stored dimensions.</param>
    /// <param name="destination">The exact red-green-blue-alpha page buffer.</param>
    /// <param name="cancellationToken">Cancels metadata, segment reads and conversion.</param>
    /// <returns>The pending page decode.</returns>
    internal static async ValueTask DecodeAsync(
        TiffStreamDirectory directory,
        ImageSize size,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        var layout = await TiffStreamLumaChromaLayout.ReadAsync(directory, size, directory.Scratch, cancellationToken).ConfigureAwait(false);
        await DecodeSegmentsAsync(directory, layout, destination, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reuses one decoded segment and any needed chroma planes during the page read.</summary>
    /// <param name="directory">The seekable input.</param>
    /// <param name="layout">The validated storage metadata.</param>
    /// <param name="destination">The red-green-blue-alpha page buffer.</param>
    /// <param name="cancellationToken">Cancels the page read.</param>
    /// <returns>The pending segment loop.</returns>
    private static async ValueTask DecodeSegmentsAsync(
        TiffStreamDirectory directory,
        TiffStreamLumaChromaLayout layout,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        var maximum = TiffLumaChromaSegmentSize.Measure(layout.Grid.Width, layout.Grid.Height, layout.Chroma.Sampling, layout.Planar, 0);
        var workspace = TiffLumaChromaWorkspace.Measure(layout.Geometry.Size, layout.Chroma, maximum.Length);
        var rented = ArrayPool<byte>.Shared.Rent(workspace.Length);
        try
        {
            using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(layout.Coding.Compression));
            var buffers = new SegmentBuffers(rented.AsMemory(0, workspace.Length), destination, workspace, new(directory.Scratch, zlib));
            for (var plane = 0; plane < layout.Planes; plane++)
            {
                for (var index = 0; index < layout.Grid.Count; index++)
                {
                    await ReadSegmentAsync(directory, layout, index, plane, buffers, cancellationToken).ConfigureAwait(false);
                }
            }

            var raster = workspace.Raster(destination.Span, buffers.Workspace.Span);
            if (!raster.FullChroma || layout.Planar)
            {
                TiffLumaChromaReconstruction.Convert(raster, cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Expands and places the visible region of a chunky segment or one of its component planes.</summary>
    /// <param name="directory">The page with its file-relative offsets.</param>
    /// <param name="layout">The page storage layout.</param>
    /// <param name="index">The spatial strip or tile index.</param>
    /// <param name="plane">The component index, or zero for chunky data.</param>
    /// <param name="buffers">The operation-owned scratch and final destination.</param>
    /// <param name="cancellationToken">Cancels decoding or reconstruction.</param>
    /// <returns>The pending segment read.</returns>
    private static async ValueTask ReadSegmentAsync(
        TiffStreamDirectory directory,
        TiffStreamLumaChromaLayout layout,
        int index,
        int plane,
        SegmentBuffers buffers,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rectangle = layout.Geometry.Place(index);
        var dimensions = TiffLumaChromaSegmentSize.Measure(layout.Grid.Width, rectangle.StoredRows, layout.Chroma.Sampling, layout.Planar, plane);
        var samples = buffers.Workspace.Slice(buffers.Layout.ChromaBytes, dimensions.Length);
        var format = layout.Coding with { Rows = dimensions.Rows };
        await TiffStreamSegmentReader.ReadAsync(buffers.Reader, directory, layout.Grid, index + (plane * layout.Grid.Count), format, samples, cancellationToken)
            .ConfigureAwait(false);
        if (layout.Predictor)
        {
            TiffPredictor.ReverseByteRows(samples.Span, dimensions.RowBytes, layout.Planar ? 1 : TiffRedGreenBlue8.Components, cancellationToken);
        }

        var raster = buffers.Layout.Raster(buffers.Destination.Span, buffers.Workspace.Span);
        if (layout.Planar)
        {
            TiffLumaChromaSamples.WritePlane(samples.Span, dimensions.Width, rectangle, raster, plane, cancellationToken);
        }
        else
        {
            TiffLumaChromaSamples.WriteUnits(samples.Span, dimensions.Width, rectangle, raster, cancellationToken);
        }
    }

    /// <summary>The memory retained across asynchronous segment reads.</summary>
    /// <param name="Workspace">Packed segment and compact chroma scratch.</param>
    /// <param name="Destination">The caller's red-green-blue-alpha destination.</param>
    /// <param name="Layout">The boundaries of the scratch planes.</param>
    /// <param name="Reader">The segment input state.</param>
    private readonly record struct SegmentBuffers(Memory<byte> Workspace, Memory<byte> Destination, TiffLumaChromaWorkspace Layout, TiffStreamSegmentReader Reader);
}
