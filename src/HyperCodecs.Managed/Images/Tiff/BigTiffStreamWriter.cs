// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes each part of a BigTIFF to a non-seekable or seekable output stream.</summary>
internal static class BigTiffStreamWriter
{
    /// <summary>The maximum bytes held while transferring metadata or samples.</summary>
    private const int BufferBytes = 65_536;

    /// <summary>Writes the directory, any out-of-line strip tables, and the input raster.</summary>
    /// <param name="pixels">The packed RGBA8 sample stream.</param>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <param name="destination">The encoded output.</param>
    /// <param name="layout">The verified strip layout.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>The encoding operation.</returns>
    internal static async ValueTask WriteAsync(
        Stream pixels,
        ImageSize size,
        Stream destination,
        BigTiffStripLayout layout,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            var scratch = buffer.AsMemory(0, BufferBytes);
            var metadata = scratch[..BigTiffDirectoryWriter.MetadataBytes];
            BigTiffDirectoryWriter.Write(metadata.Span, size, layout);
            await destination.WriteAsync(metadata, cancellationToken).ConfigureAwait(false);
            if (layout.Count > 1)
            {
                await WriteTableAsync(destination, layout, scratch, offsets: true, cancellationToken).ConfigureAwait(false);
                await WriteTableAsync(destination, layout, scratch, offsets: false, cancellationToken).ConfigureAwait(false);
            }

            await WritePixelsAsync(pixels, destination, scratch, layout, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Writes an out-of-line table without allocating storage for all its values.</summary>
    /// <param name="destination">The encoded output.</param>
    /// <param name="layout">The verified strip layout.</param>
    /// <param name="scratch">Scratch storage sized to a whole number of LONG8 values.</param>
    /// <param name="offsets">Whether to write offsets rather than byte counts.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>The table write operation.</returns>
    private static async ValueTask WriteTableAsync(
        Stream destination,
        BigTiffStripLayout layout,
        Memory<byte> scratch,
        bool offsets,
        CancellationToken cancellationToken)
    {
        var blockValues = scratch.Length / sizeof(ulong);
        var first = 0;
        while (first < layout.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = Math.Min(layout.Count - first, blockValues);
            var block = scratch[..(values * sizeof(ulong))];
            BigTiffDirectoryWriter.WriteStripValues(block.Span, layout, first, offsets);
            await destination.WriteAsync(block, cancellationToken).ConfigureAwait(false);
            first += values;
        }
    }

    /// <summary>Copies the raster in blocks and keeps consecutive strip starts aligned.</summary>
    /// <param name="pixels">The packed RGBA8 sample stream.</param>
    /// <param name="destination">The encoded output.</param>
    /// <param name="scratch">Reusable transfer storage.</param>
    /// <param name="layout">The verified strip layout.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>The raster write operation.</returns>
    private static async ValueTask WritePixelsAsync(
        Stream pixels,
        Stream destination,
        Memory<byte> scratch,
        BigTiffStripLayout layout,
        CancellationToken cancellationToken)
    {
        var padding = scratch[..layout.Padding];
        if (padding.IsEmpty)
        {
            await CopyAsync(pixels, destination, scratch, layout.PixelBytes, cancellationToken).ConfigureAwait(false);
            return;
        }

        for (var strip = 1; strip < layout.Count; strip++)
        {
            await CopyAsync(pixels, destination, scratch, layout.FullBytes, cancellationToken).ConfigureAwait(false);
            padding.Span.Clear();
            await destination.WriteAsync(padding, cancellationToken).ConfigureAwait(false);
        }

        await CopyAsync(pixels, destination, scratch, layout.ByteCount(layout.Count - 1), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Transfers an exact byte count using the provided buffer only.</summary>
    /// <param name="pixels">The packed RGBA8 sample stream.</param>
    /// <param name="destination">The encoded output.</param>
    /// <param name="scratch">Reusable transfer storage.</param>
    /// <param name="remaining">Bytes to consume from the input stream.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>The pending transfer.</returns>
    private static async ValueTask CopyAsync(
        Stream pixels,
        Stream destination,
        Memory<byte> scratch,
        ulong remaining,
        CancellationToken cancellationToken)
    {
        while (remaining != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = (int)Math.Min((ulong)scratch.Length, remaining);
            var block = scratch[..length];
            await pixels.ReadExactlyAsync(block, cancellationToken).ConfigureAwait(false);
            await destination.WriteAsync(block, cancellationToken).ConfigureAwait(false);
            remaining -= (ulong)length;
        }
    }
}
