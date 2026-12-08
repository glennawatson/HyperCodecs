// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Decodes and converts one TIFF page by spatial segment.</summary>
internal static class TiffPagePixels
{
    /// <summary>Writes the page without decoding pixels of any other page.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="output">The exact packed red-green-blue-alpha output buffer.</param>
    /// <param name="cancellationToken">Cancels segment decoding or row conversion.</param>
    /// <exception cref="InvalidDataException">A decoded segment cannot fit in one sample buffer.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        if (layout.Coding.Compression == TiffCompression.Jpeg)
        {
            TiffJpegPixels.Decode(source, layout, output, cancellationToken);
            return;
        }

        if (layout.Samples.Photo == TiffPhotometric.LumaChroma)
        {
            TiffLumaChromaPixels.Decode(source, layout, output, cancellationToken);
            return;
        }

        DecodeSamples(source, layout, output, null, cancellationToken);
    }

    /// <summary>Decodes ordinary sample strips or tiles to a packed raster.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="output">The exact packed page buffer.</param>
    /// <param name="raster">The packed output description, or null for red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels decoding and row conversion.</param>
    /// <exception cref="InvalidDataException">A decoded segment cannot fit in one sample buffer.</exception>
    internal static void DecodeSamples(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, TiffRasterOutput? raster, CancellationToken cancellationToken)
    {
        var rowBytes = layout.Samples.RowBytes(layout.Geometry.Width);
        var format = raster?.Format;
        if (CanDecodeDirectStrips(source, layout, output, format))
        {
            DecodeDirectStrips(source, layout, output, rowBytes, format, cancellationToken);
            return;
        }

        if (layout.Coding.Compression == TiffCompression.Uncompressed
            && !layout.Coding.LeastSignificantBitFirst && !layout.Samples.HorizontalPredictor && !layout.Samples.Planar)
        {
            DecodePacked(source, layout, output, rowBytes, raster, cancellationToken);
            return;
        }

        var planeBytes = (long)rowBytes * layout.Geometry.Height;
        if (planeBytes > Array.MaxLength / layout.Samples.Planes)
        {
            throw new InvalidDataException("A TIFF segment does not fit in one sample buffer.");
        }

        var buffer = ArrayPool<byte>.Shared.Rent((int)planeBytes * layout.Samples.Planes);
        try
        {
            DecodeBuffered(source, layout, output, rowBytes, buffer, raster, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Checks whether strips can be expanded straight into their final packed raster.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="output">The packed page buffer.</param>
    /// <param name="format">The packed raster format, or null for red-green-blue-alpha.</param>
    /// <returns>Whether the direct strip reader can write this raster.</returns>
    private static bool CanDecodeDirectStrips(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, TiffRasterFormat? format) =>
        !layout.Geometry.Tiled && TiffNativeRows.CanTransfer(layout.Samples, format)
        && (format.HasValue || (layout.Coding.Compression == TiffCompression.Zstandard && !source.Overlaps(output)));

    /// <summary>Writes byte-aligned strips without allocating a separate sample buffer.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The matching packed-strip layout.</param>
    /// <param name="output">The exact packed page buffer.</param>
    /// <param name="rowBytes">The number of bytes in each encoded and output row.</param>
    /// <param name="format">The packed raster format, or null for red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels segment decoding or conversion.</param>
    private static void DecodeDirectStrips(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, int rowBytes, TiffRasterFormat? format, CancellationToken cancellationToken)
    {
        var coding = layout.Coding;
        var raw = coding.Compression == TiffCompression.Uncompressed && !coding.LeastSignificantBitFirst && !layout.Samples.HorizontalPredictor;
        using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(coding.Compression), managed: true);
        for (var index = 0; index < layout.Segments; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rectangle = layout.Geometry.Place(index);
            var encoded = layout.EncodedSegment(source, index, 0);
            var target = output.Slice(rectangle.Y * rowBytes, rectangle.StoredRows * rowBytes);
            if (raw)
            {
                TiffNativeRows.Transfer(BorrowRaw(encoded, target.Length), target, layout.Samples, format, cancellationToken);
                continue;
            }

            Expand(encoded, target, coding with { Rows = rectangle.StoredRows }, layout.Samples, rowBytes, zlib, cancellationToken);
            TiffNativeRows.Transfer(target, target, layout.Samples, format, cancellationToken);
        }
    }

    /// <summary>Converts packed rows of uncompressed interleaved segments in place.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="output">The packed red-green-blue-alpha page.</param>
    /// <param name="rowBytes">The byte stride of a stored row.</param>
    /// <param name="raster">The packed output description, or null for red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels row conversion.</param>
    /// <exception cref="InvalidDataException">An uncompressed segment is truncated.</exception>
    private static void DecodePacked(ReadOnlySpan<byte> source, TiffPageLayout layout, Span<byte> output, int rowBytes, TiffRasterOutput? raster, CancellationToken cancellationToken)
    {
        for (var index = 0; index < layout.Segments; index++)
        {
            var rectangle = layout.Geometry.Place(index);
            var packed = layout.EncodedSegment(source, index, 0);
            var samples = BorrowRaw(packed, (long)rowBytes * rectangle.StoredRows);
            WriteSegment(samples, layout, rectangle, rowBytes, output, raster, cancellationToken);
        }
    }

    /// <summary>Uses one reusable buffer for the decompressed planes of each segment.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="output">The packed red-green-blue-alpha page.</param>
    /// <param name="rowBytes">The byte stride of a stored row.</param>
    /// <param name="buffer">Space for the full encoded dimensions of one segment.</param>
    /// <param name="raster">The packed output description, or null for red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels expansion, prediction and conversion.</param>
    private static void DecodeBuffered(
        ReadOnlySpan<byte> source,
        TiffPageLayout layout,
        Span<byte> output,
        int rowBytes,
        Span<byte> buffer,
        TiffRasterOutput? raster,
        CancellationToken cancellationToken)
    {
        using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(layout.Coding.Compression));
        for (var index = 0; index < layout.Segments; index++)
        {
            var rectangle = layout.Geometry.Place(index);
            var planeBytes = rowBytes * rectangle.StoredRows;
            var coding = layout.Coding with { Rows = rectangle.StoredRows };
            for (var plane = 0; plane < layout.Samples.Planes; plane++)
            {
                var samples = buffer.Slice(plane * planeBytes, planeBytes);
                Expand(layout.EncodedSegment(source, index, plane), samples, coding, layout.Samples, rowBytes, zlib, cancellationToken);
            }

            WriteSegment(buffer, layout, rectangle, rowBytes, output, raster, cancellationToken);
        }
    }

    /// <summary>Expands and depredicts a single strip or tile plane.</summary>
    /// <param name="encoded">The encoded segment bytes.</param>
    /// <param name="output">The exact packed sample buffer.</param>
    /// <param name="coding">The segment compression and fill order.</param>
    /// <param name="samples">The sample representation.</param>
    /// <param name="rowBytes">The byte stride of a stored row.</param>
    /// <param name="zlib">The shared Deflate decoder, when used.</param>
    /// <param name="cancellationToken">Cancels expansion or prediction.</param>
    private static void Expand(
        ReadOnlySpan<byte> encoded,
        Span<byte> output,
        TiffSegmentFormat coding,
        TiffSampleLayout samples,
        int rowBytes,
        BoundedZlibSession zlib,
        CancellationToken cancellationToken)
    {
        if (coding is { Compression: TiffCompression.Uncompressed, LeastSignificantBitFirst: true })
        {
            TiffCompression.ReverseBytes(BorrowRaw(encoded, output.Length), output, 0, cancellationToken);
        }
        else
        {
            TiffCompression.Decode(encoded, output, coding, zlib, cancellationToken);
        }

        if (samples.HorizontalPredictor)
        {
            TiffPredictor.Reverse(output, rowBytes, samples, cancellationToken);
        }
    }

    /// <summary>Borrows exactly the samples needed from an uncompressed segment.</summary>
    /// <param name="encoded">The encoded segment bytes.</param>
    /// <param name="length">The required number of sample bytes.</param>
    /// <returns>The packed samples.</returns>
    /// <exception cref="InvalidDataException">The segment is truncated.</exception>
    private static ReadOnlySpan<byte> BorrowRaw(ReadOnlySpan<byte> encoded, long length) => length <= encoded.Length
        ? encoded[..(int)length]
        : throw new InvalidDataException("Truncated uncompressed TIFF segment.");

    /// <summary>Converts only the visible rectangle covered by a strip or tile.</summary>
    /// <param name="data">The packed planes of the segment.</param>
    /// <param name="layout">The selected page's layout.</param>
    /// <param name="rectangle">The placement and visible size of the segment.</param>
    /// <param name="rowBytes">The byte stride in one packed plane.</param>
    /// <param name="output">The packed red-green-blue-alpha page.</param>
    /// <param name="raster">The packed output description, or null for red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels row conversion.</param>
    private static void WriteSegment(
        ReadOnlySpan<byte> data,
        TiffPageLayout layout,
        TiffSegmentRectangle rectangle,
        int rowBytes,
        Span<byte> output,
        TiffRasterOutput? raster,
        CancellationToken cancellationToken)
    {
        var size = layout.Geometry.Size;
        var pixelBytes = TiffNativeRows.BytesPerPixel(raster?.Format);
        var rowLength = rectangle.Width * pixelBytes;
        var planeBytes = rowBytes * rectangle.StoredRows;
        for (var row = 0; row < rectangle.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = (((rectangle.Y + row) * size.Width) + rectangle.X) * pixelBytes;
            var target = output.Slice(offset, rowLength);
            if (raster is { } native)
            {
                TiffNativeRows.Write(data, layout, planeBytes, row * rowBytes, target, native, cancellationToken);
                continue;
            }

            TiffColorRows.Write(data, layout, planeBytes, row * rowBytes, target, TiffRasterConversion.Nearest);
        }
    }
}
