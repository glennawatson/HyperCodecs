// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Decodes a TIFF page to packed, white-is-one rows (TIFF 6.0 §§3, 10, 11 and 15).</summary>
internal static class TiffBilevelPage
{
    /// <summary>Expands compressed strips directly into the output and reuses one buffer for compressed tiles.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected bilevel page layout.</param>
    /// <param name="output">The exact packed destination.</param>
    /// <param name="cancellationToken">Cancels segment decoding and bit conversion.</param>
    internal static void Decode(ReadOnlySpan<byte> source, scoped in TiffPageLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        var geometry = layout.Geometry;
        var storedStride = ImageSize.BilevelRowBytes(geometry.Width);
        var raw = layout.Coding.Compression == TiffCompression.Uncompressed;
        var tile = geometry.Tiled && !raw ? RentTile(storedStride, geometry.Height) : null;
        try
        {
            DecodeSegments(source, in layout, output, tile, storedStride, cancellationToken);
        }
        finally
        {
            if (tile is not null)
            {
                ArrayPool<byte>.Shared.Return(tile);
            }
        }
    }

    /// <summary>Decodes the independently coded segments in directory order.</summary>
    /// <param name="source">The complete TIFF file.</param>
    /// <param name="layout">The selected page layout.</param>
    /// <param name="output">The exact packed destination.</param>
    /// <param name="tile">Reusable scratch, present only for compressed tiles.</param>
    /// <param name="storedStride">The bytes per encoded row of a segment.</param>
    /// <param name="cancellationToken">Cancels between segments and during decompression.</param>
    private static void DecodeSegments(ReadOnlySpan<byte> source, scoped in TiffPageLayout layout, Span<byte> output, Span<byte> tile, int storedStride, CancellationToken cancellationToken)
    {
        var geometry = layout.Geometry;
        var raw = layout.Coding.Compression == TiffCompression.Uncompressed;
        var invert = layout.Samples.Photo == TiffPhotometric.WhiteIsZero;
        var reverse = raw && layout.Coding.LeastSignificantBitFirst;
        var stride = ImageSize.BilevelRowBytes(geometry.Size.Width);
        using var zlib = new BoundedZlibSession(TiffCompression.IsDeflate(layout.Coding.Compression));
        for (var index = 0; index < layout.Segments; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rectangle = geometry.Place(index);
            var encoded = layout.EncodedSegment(source, index, 0);
            var rows = output[(rectangle.Y * stride)..];
            if (raw)
            {
                var samples = ReadRaw(encoded, storedStride, rectangle.StoredRows);
                TiffBilevelRows.Write(samples, rows, new(rectangle, storedStride, stride, invert, reverse), cancellationToken);
                continue;
            }

            var length = storedStride * rectangle.StoredRows;
            var segment = tile.IsEmpty ? rows[..length] : tile[..length];
            TiffCompression.Decode(encoded, segment, layout.Coding with { Rows = rectangle.StoredRows }, zlib, cancellationToken);
            TiffBilevelRows.Write(segment, rows, new(rectangle, storedStride, stride, invert, false), cancellationToken);
        }
    }

    /// <summary>Checks and borrows the packed bytes of an uncompressed segment.</summary>
    /// <param name="encoded">The segment bytes.</param>
    /// <param name="stride">The number of bytes per encoded row.</param>
    /// <param name="rows">The number of encoded rows.</param>
    /// <returns>The exact segment samples.</returns>
    /// <exception cref="InvalidDataException">An uncompressed segment is truncated.</exception>
    private static ReadOnlySpan<byte> ReadRaw(ReadOnlySpan<byte> encoded, int stride, int rows)
    {
        var length = (long)stride * rows;
        return length <= encoded.Length ? encoded[..(int)length] : throw new InvalidDataException("Truncated uncompressed TIFF segment.");
    }

    /// <summary>Rents space for a full encoded tile, including its clipped edges.</summary>
    /// <param name="stride">The number of bytes per encoded tile row.</param>
    /// <param name="rows">The number of encoded tile rows.</param>
    /// <returns>The rented scratch array.</returns>
    /// <exception cref="InvalidDataException">The tile is too large for a single buffer.</exception>
    private static byte[] RentTile(int stride, int rows)
    {
        var length = (long)stride * rows;
        return length <= Array.MaxLength ? ArrayPool<byte>.Shared.Rent((int)length) : throw new InvalidDataException("The TIFF tile does not fit in one sample buffer.");
    }
}
