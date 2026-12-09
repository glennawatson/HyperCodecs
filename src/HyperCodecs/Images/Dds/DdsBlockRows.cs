// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Decodes the block rows of a compressed mipmap level.</summary>
internal static class DdsBlockRows
{
    /// <summary>Decodes a block-compressed level and clips its edge blocks to the image.</summary>
    /// <param name="source">The checked compressed level.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="size">The logical mipmap dimensions.</param>
    /// <param name="pitch">The stored block-row pitch in bytes.</param>
    /// <param name="format">The block encoding.</param>
    /// <param name="cancellationToken">Cancels between block rows.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, int pitch, DdsBlockFormat format, CancellationToken cancellationToken)
    {
        const int edge = DdsBlockDecoder.Edge;
        var (width, height) = size;
        var blockLength = DdsBlockDecoder.GetBlockLength(format);
        var stride = width * ImageSize.PixelBytes;
        Span<byte> scratch = stackalloc byte[DdsBlockDecoder.DecodedLength];
        for (var y = 0; y < height; y += edge)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = destination[(y * stride)..];
            var block = source.Slice((y / edge) * pitch, pitch);
            var rows = Math.Min(edge, height - y);
            for (var x = 0; x < width; x += edge)
            {
                var pixels = row[(x * ImageSize.PixelBytes)..];
                var columns = Math.Min(edge, width - x);
                if (rows == edge && columns == edge)
                {
                    DdsBlockDecoder.Decode(block, pixels, stride, format);
                }
                else
                {
                    DdsBlockDecoder.Decode(block, scratch, format);
                    CopyEdge(scratch, pixels, stride, columns, rows);
                }

                block = block[blockLength..];
            }
        }
    }

    /// <summary>Copies the in-bounds portion of a decoded edge block.</summary>
    /// <param name="block">The full decoded block.</param>
    /// <param name="destination">The image starting at the block's corner.</param>
    /// <param name="stride">The destination row pitch.</param>
    /// <param name="columns">The number of in-bounds pixels per row.</param>
    /// <param name="rows">The number of in-bounds rows.</param>
    private static void CopyEdge(ReadOnlySpan<byte> block, Span<byte> destination, int stride, int columns, int rows)
    {
        var width = columns * ImageSize.PixelBytes;
        for (var row = 0; row < rows; row++)
        {
            block.Slice(row * DdsBlockDecoder.RowBytes, width).CopyTo(destination.Slice(row * stride, width));
        }
    }
}
