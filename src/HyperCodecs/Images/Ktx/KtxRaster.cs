// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images.Ktx;

/// <summary>Unpacks KTX rows and compressed blocks into one image's destination.</summary>
internal static class KtxRaster
{
    /// <summary>The specified block stride for this layout.</summary>
    private const int BlockStride = KtxPixelFormat.BlockEdge * ImageSize.PixelBytes;

    /// <summary>The specified block pixels for this layout.</summary>
    private const int BlockPixels = KtxPixelFormat.BlockEdge * BlockStride;

    /// <summary>Reads KTX texel or BC rows and normalizes the presentation.</summary>
    /// <param name="source">The stored bytes of one image.</param>
    /// <param name="destination">The exact packed RGBA image span.</param>
    /// <param name="layout">The stored image layout.</param>
    /// <param name="token">Cancels decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, in KtxLayout layout, CancellationToken token)
    {
        if (layout.Format.IsRedGreenBlueAlpha8 && layout.Transform.Identity)
        {
            KtxRasterCopy.Copy(source, destination, token);
            return;
        }

        if (layout.Format.BlockFormat is not { } blockFormat)
        {
            ReadTexels(source, destination, layout, token);
            return;
        }

        if (layout.Transform.Identity)
        {
            DdsBlockRows.Decode(source, destination, layout.Size, layout.RowStride, blockFormat, token);
            return;
        }

        ReadBlocks(source, destination, layout, blockFormat, token);
    }

    /// <summary>Converts stored rows to logical RGBA scanlines.</summary>
    /// <param name="source">The stored rows.</param>
    /// <param name="destination">The packed output image.</param>
    /// <param name="layout">The image layout and metadata.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadTexels(ReadOnlySpan<byte> source, Span<byte> destination, in KtxLayout layout, CancellationToken token)
    {
        var stride = layout.Size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var index = layout.Transform.FlipY ? layout.Size.Height - row - 1 : row;
            var output = destination.Slice(index * stride, stride);
            KtxTexelRows.Convert(source.Slice(row * layout.RowStride, layout.RowStride), output, layout.Format, layout.BigEndian);
            KtxPresentation.Transform(output, layout.Transform);
        }
    }

    /// <summary>Decodes KTX BC blocks and clips edge blocks to the logical dimensions.</summary>
    /// <param name="source">The stored block rows.</param>
    /// <param name="destination">The packed output image.</param>
    /// <param name="layout">The image layout and metadata.</param>
    /// <param name="format">The block encoding.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void ReadBlocks(
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        in KtxLayout layout,
        DdsBlockFormat format,
        CancellationToken token)
    {
        Span<byte> block = stackalloc byte[BlockPixels];
        var blockBytes = layout.Format.TexelBytes;
        var rowCount = layout.Format.Units(layout.Size.Height);
        var stride = layout.Size.Width * ImageSize.PixelBytes;
        for (var blockY = 0; blockY < rowCount; blockY++)
        {
            token.ThrowIfCancellationRequested();
            var row = source.Slice(blockY * layout.RowStride, layout.RowStride);
            var y = blockY * KtxPixelFormat.BlockEdge;
            for (var offset = 0; offset < row.Length; offset += blockBytes)
            {
                DdsBlockDecoder.Decode(row.Slice(offset, blockBytes), block, format);
                var x = (offset / blockBytes) * KtxPixelFormat.BlockEdge;
                CopyBlock(block, destination, x, y, layout);
            }

            var copiedRows = Math.Min(KtxPixelFormat.BlockEdge, layout.Size.Height - y);
            for (var rowIndex = 0; rowIndex < copiedRows; rowIndex++)
            {
                var target = DestinationRow(y + rowIndex, layout);
                KtxPresentation.Transform(destination.Slice(target * stride, stride), layout.Transform);
            }
        }
    }

    /// <summary>Copies the valid portion of a BC block into the logical image.</summary>
    /// <param name="block">The four-by-four decoded block.</param>
    /// <param name="destination">The packed output image.</param>
    /// <param name="x">The block's leftmost pixel.</param>
    /// <param name="y">The block's first stored row.</param>
    /// <param name="layout">The image dimensions and orientation.</param>
    private static void CopyBlock(ReadOnlySpan<byte> block, Span<byte> destination, int x, int y, in KtxLayout layout)
    {
        var widths = Math.Min(KtxPixelFormat.BlockEdge, layout.Size.Width - x) * ImageSize.PixelBytes;
        var height = Math.Min(KtxPixelFormat.BlockEdge, layout.Size.Height - y);
        for (var row = 0; row < height; row++)
        {
            var output = ((DestinationRow(y + row, layout) * layout.Size.Width) + x) * ImageSize.PixelBytes;
            block.Slice(row * BlockStride, widths).CopyTo(destination[output..]);
        }
    }

    /// <summary>Maps a stored row to its logical row number.</summary>
    /// <param name="row">The stored row number.</param>
    /// <param name="layout">The dimensions and orientation.</param>
    /// <returns>The logical row number.</returns>
    private static int DestinationRow(int row, in KtxLayout layout) =>
        layout.Transform.FlipY ? layout.Size.Height - row - 1 : row;
}
