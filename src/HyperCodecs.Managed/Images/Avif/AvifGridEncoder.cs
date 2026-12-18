// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Encodes independently predicted monochrome AVIF tiles without staging an expanded canvas.</summary>
internal static class AvifGridEncoder
{
    /// <summary>The fixed number of tile lengths reserved on the stack for small grids.</summary>
    private const int StackTileCount = 64;

    /// <summary>An initial compressed staging estimate in bytes per tile.</summary>
    private const int InitialBytesPerTile = 128;

    /// <summary>The encoded dimensions of each tile, including partial edge tiles.</summary>
    private static readonly ImageSize TileSize = new(AvifGridLayout.TileSide, AvifGridLayout.TileSide);

    /// <summary>Writes the grid only after all of its tiles have been validated and encoded.</summary>
    /// <param name="pixels">The opaque monochrome input raster.</param>
    /// <param name="layout">The grid dimensions and ordering.</param>
    /// <param name="destination">Receives the complete AVIF file.</param>
    /// <param name="cancellationToken">Cancels tile encoding or the final container write.</param>
    /// <exception cref="ArgumentOutOfRangeException">The input length does not match the raster dimensions.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, AvifGridLayout layout, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, layout.Size.RedGreenBlueAlphaByteCount, nameof(pixels));
        int[]? rented = null;
        Span<int> lengths = layout.Count <= StackTileCount ? stackalloc int[StackTileCount] : rented = ArrayPool<int>.Shared.Rent(layout.Count);
        try
        {
            Write(pixels, layout, lengths[..layout.Count], destination, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Caches only compressed tiles until their file-relative offsets can be written.</summary>
    /// <param name="pixels">The visible RGBA samples.</param>
    /// <param name="layout">The grid dimensions and ordering.</param>
    /// <param name="lengths">Storage for each coded tile size.</param>
    /// <param name="destination">Receives the encoded file.</param>
    /// <param name="cancellationToken">Cancels between tiles.</param>
    [SkipLocalsInit]
    private static void Write(ReadOnlySpan<byte> pixels, AvifGridLayout layout, Span<int> lengths, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var packets = ArrayPool<byte>.Shared.Rent(Math.Max(AvifEncoder.PacketCapacity, layout.Count * InitialBytesPerTile));
        try
        {
            Span<uint> tile = stackalloc uint[AvifGridLayout.TileSide * AvifGridLayout.TileSide];
            var tileBytes = MemoryMarshal.AsBytes(tile);
            var written = 0;
            for (var index = 0; index < lengths.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var region = layout.Region(index, TileSize);
                GatherTile(pixels[region.Offset..], layout.Size.Width, region.Size, tile);
                EnsureSpace(ref packets, written);
                var length = AvifEncoder.EncodePacket(tileBytes, TileSize, TileSize, AvifGridLayout.TileSide, packets.AsSpan(written), cancellationToken);
                lengths[index] = length;
                written += length;
            }

            var header = AvifGridContainer.HeaderCapacity + (AvifGridContainer.HeaderPerTile * lengths.Length);
            var output = destination.GetSpan(header + written);
            destination.Advance(AvifGridContainer.Write(output, layout, lengths, packets.AsSpan(0, written), cancellationToken));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(packets);
        }
    }

    /// <summary>Gathers visible pixels and extends the last column and row into clipped tile padding.</summary>
    /// <param name="pixels">The input starting at the first visible tile pixel.</param>
    /// <param name="stride">The distance between input rows in pixels.</param>
    /// <param name="visible">The visible tile dimensions.</param>
    /// <param name="tile">One reusable aligned tile buffer.</param>
    private static void GatherTile(ReadOnlySpan<byte> pixels, int stride, ImageSize visible, Span<uint> tile)
    {
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        for (var y = 0; y < visible.Height; y++)
        {
            var source = words.Slice(y * stride, visible.Width);
            var row = tile.Slice(y * AvifGridLayout.TileSide, AvifGridLayout.TileSide);
            source.CopyTo(row);
            row[visible.Width..].Fill(source[^1]);
        }

        var lastRow = tile.Slice((visible.Height - 1) * AvifGridLayout.TileSide, AvifGridLayout.TileSide);
        for (var y = visible.Height; y < AvifGridLayout.TileSide; y++)
        {
            lastRow.CopyTo(tile[(y * AvifGridLayout.TileSide)..]);
        }
    }

    /// <summary>Ensures that the next tile fits in the pooled staging buffer.</summary>
    /// <param name="packets">The pooled staging buffer, replaced if necessary.</param>
    /// <param name="length">The prefix containing the existing tile bytes.</param>
    private static void EnsureSpace(ref byte[] packets, int length)
    {
        var required = length + AvifEncoder.PacketCapacity;
        if (packets.Length >= required)
        {
            return;
        }

        var grown = ArrayPool<byte>.Shared.Rent(Math.Max(required, packets.Length * sizeof(ushort)));
        packets.AsSpan(0, length).CopyTo(grown);
        ArrayPool<byte>.Shared.Return(packets);
        packets = grown;
    }
}
