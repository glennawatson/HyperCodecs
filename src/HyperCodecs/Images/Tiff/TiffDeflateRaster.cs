// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Applies TIFF's RGBA8 horizontal predictor and writes one RFC 1950 stream per strip.</summary>
internal static class TiffDeflateRaster
{
    /// <summary>The strip target recommended by the Adobe Photoshop TIFF technical notes.</summary>
    internal const int TargetStripBytes = 32_768;

    /// <summary>The strip count up to which the byte-count table fits on the stack.</summary>
    internal const int StackStripCount = 64;

    /// <summary>The size of an RGBA8 sample group.</summary>
    private const int PixelBytes = ImageSize.PixelBytes;

    /// <summary>Writes all strips once, preserving their individual compressed lengths.</summary>
    /// <param name="pixels">The complete raster.</param>
    /// <param name="layout">The strip dimensions and payload alignment.</param>
    /// <param name="lengths">One compressed byte count per strip.</param>
    /// <param name="payload">The staged compressed bytes.</param>
    /// <param name="cancellationToken">Cancels between prediction and compression blocks.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, TiffDeflateRasterLayout layout, Span<int> lengths, TiffStripPayload payload, CancellationToken cancellationToken)
    {
        using var encoder = ZlibMemberWriterSession.Open(payload);
        var buffer = ArrayPool<byte>.Shared.Rent(Math.Min(pixels.Length, TargetStripBytes));
        try
        {
            var scratch = buffer.AsSpan(0, Math.Min(buffer.Length, TargetStripBytes));
            for (var strip = 0; strip < lengths.Length; strip++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                payload.Buffer.Pad(Padding(payload.Length, layout.Alignment));
                var start = payload.Length;
                var count = Math.Min(pixels.Length, layout.StripBytes);
                EncodeStrip(pixels[..count], layout.RowBytes, scratch, encoder, cancellationToken);
                lengths[strip] = checked((int)(payload.Length - start));
                pixels = pixels[count..];
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Computes the zero bytes needed to align the next strip.</summary>
    /// <param name="offset">The current byte count.</param>
    /// <param name="alignment">The power-of-two alignment.</param>
    /// <returns>The padding size in bytes.</returns>
    internal static int Padding(long offset, int alignment) => (int)(-offset & (alignment - 1));

    /// <summary>Writes the difference from the previous pixel's same component, resetting at each row.</summary>
    /// <param name="pixels">The source block, including the previous pixel if the block starts within a row.</param>
    /// <param name="position">The start of the block to predict.</param>
    /// <param name="rowBytes">The uncompressed row length.</param>
    /// <param name="rowOffset">The position within the current row.</param>
    /// <param name="destination">The complete predicted block.</param>
    internal static void Predict(ReadOnlySpan<byte> pixels, int position, long rowBytes, long rowOffset, Span<byte> destination)
    {
        // TIFF 6.0 section 14: the first sample of each component is unchanged; later samples subtract their left neighbors.
        while (!destination.IsEmpty)
        {
            var count = (int)Math.Min(rowBytes - rowOffset, destination.Length);
            var head = rowOffset == 0 ? PixelBytes : 0;
            pixels.Slice(position, head).CopyTo(destination);
            var start = position + head;
            var length = count - head;
            if (length > 0)
            {
                ImageByteDifference.Write(pixels.Slice(start, length), pixels.Slice(start - PixelBytes, length), destination.Slice(head, length), vectorize: true);
            }

            position += count;
            destination = destination[count..];
            rowOffset = 0;
        }
    }

    /// <summary>Predicts and compresses a strip in bounded blocks, including very wide rows.</summary>
    /// <param name="pixels">The current strip.</param>
    /// <param name="rowBytes">The uncompressed row length.</param>
    /// <param name="scratch">The prediction workspace.</param>
    /// <param name="encoder">The compressor that writes the strip payload.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    private static void EncodeStrip(ReadOnlySpan<byte> pixels, int rowBytes, Span<byte> scratch, ZlibMemberWriterSession encoder, CancellationToken cancellationToken)
    {
        // Adobe Photoshop TIFF Technical Notes, Deflate/Inflate Compression: each strip is one complete zlib member.
        encoder.Begin();
        for (var start = 0; start < pixels.Length;)
        {
            var block = scratch[..Math.Min(scratch.Length, pixels.Length - start)];
            Predict(pixels, start, rowBytes, start % rowBytes, block);
            start += block.Length;
            encoder.Write(block, start == pixels.Length, cancellationToken);
        }
    }
}
