// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Decodes flat OpenEXR scanline and single-level tiled images.</summary>
internal static class OpenExrImage
{
    /// <summary>The working limit for the expanded size of one compressed chunk.</summary>
    private const int MaximumCompressedChunkBytes = 64 * 1024 * 1024;

    /// <summary>Writes straight-alpha RGBA8 without tone mapping or colour management.</summary>
    /// <param name="source">The complete OpenEXR file.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The dimensions of the data window.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize DecodeRedGreenBlueAlpha8(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        Decode(source, new([], destination), cancellationToken);

    /// <summary>Decodes the chunks identified by the offset table.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The output buffer and pixel format.</param>
    /// <param name="cancellationToken">Cancels header parsing and chunk decoding.</param>
    /// <returns>The dimensions of the data window.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="InvalidDataException">The offset table is truncated.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, OpenExrOutput destination, CancellationToken cancellationToken)
    {
        var header = OpenExrHeader.Read(source.Span, cancellationToken);
        var channels = header.Channels.GetOutputChannels();
        var grid = OpenExrChunkGrid.Create(header);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Capacity, header.Size.RedGreenBlueAlphaByteCount, nameof(destination));
        var table = source.Span[header.OffsetTable..];
        if (grid.Count > table.Length / sizeof(ulong))
        {
            throw new InvalidDataException("Truncated OpenEXR chunk offset table.");
        }

        var chunkDataStart = header.OffsetTable + (grid.Count * sizeof(ulong));
        byte[]? scratch = null;
        BoundedZlibSession? zlib = null;
        try
        {
            for (var index = 0; index < grid.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var region = grid.GetRegion(index);
                var packed = ReadChunk(source, header, grid, index, chunkDataStart, region, out var rawLength);

                // The encoder stores the original bytes if compression would not shrink them.
                var raw = packed.Length == rawLength ? packed.Span : ExpandChunk(packed, rawLength, header, grid, ref scratch, ref zlib, cancellationToken);
                destination.WriteChunk(raw, channels, header.Size.Width, region, cancellationToken);
            }
        }
        finally
        {
            zlib?.Dispose();
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }

        return header.Size;
    }

    /// <summary>Reads the bounded raw or compressed payload identified by an offset-table entry.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="header">The file attributes.</param>
    /// <param name="grid">The chunk grid.</param>
    /// <param name="index">The expected index in the chunk table.</param>
    /// <param name="chunkDataStart">The first possible byte offset of a chunk.</param>
    /// <param name="region">The output area covered by the chunk.</param>
    /// <param name="rawLength">The expanded length implied by the chunk geometry.</param>
    /// <returns>The complete encoded payload.</returns>
    /// <exception cref="InvalidDataException">The chunk offset, coordinates or length is invalid.</exception>
    private static ReadOnlyMemory<byte> ReadChunk(
        ReadOnlyMemory<byte> source,
        in OpenExrHeader header,
        in OpenExrChunkGrid grid,
        int index,
        int chunkDataStart,
        OpenExrRegion region,
        out long rawLength)
    {
        var offset = BinaryPrimitives.ReadUInt64LittleEndian(source.Span[(header.OffsetTable + (index * sizeof(ulong)))..]);
        if (offset < (ulong)chunkDataStart || offset >= (ulong)source.Length)
        {
            throw new InvalidDataException("OpenEXR chunk offset points outside pixel data.");
        }

        var chunk = source[(int)offset..];
        var packedLength = grid.ReadPayloadLength(chunk.Span, index, header.Top);
        var packed = chunk[grid.ChunkHeaderSize..];
        rawLength = (long)region.Width * region.Height * header.Channels.BytesPerPixel;
        if (packedLength <= 0 || packedLength > packed.Length || packedLength > rawLength)
        {
            throw new InvalidDataException("Invalid OpenEXR chunk length.");
        }

        return packed[..packedLength];
    }

    /// <summary>Expands a compressed chunk into a reusable two-part scratch buffer.</summary>
    /// <param name="packed">The chunk payload.</param>
    /// <param name="rawLength">The expanded length computed from the geometry.</param>
    /// <param name="header">The file attributes.</param>
    /// <param name="grid">The chunk grid.</param>
    /// <param name="scratch">The pool rental, if the previous chunk needed it.</param>
    /// <param name="zlib">The optional inflater shared by compressed ZIP chunks.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <returns>The original planar scanlines.</returns>
    /// <exception cref="InvalidDataException">An uncompressed chunk is shorter than its pixel data.</exception>
    /// <exception cref="NotSupportedException">The expanded chunk exceeds the decoder's scratch limit.</exception>
    private static ReadOnlySpan<byte> ExpandChunk(
        ReadOnlyMemory<byte> packed,
        long rawLength,
        scoped in OpenExrHeader header,
        scoped in OpenExrChunkGrid grid,
        scoped ref byte[]? scratch,
        scoped ref BoundedZlibSession? zlib,
        CancellationToken cancellationToken)
    {
        if (header.Compression == OpenExrCompression.None)
        {
            throw new InvalidDataException("Truncated uncompressed OpenEXR chunk.");
        }

        if (rawLength > MaximumCompressedChunkBytes)
        {
            throw new NotSupportedException("An expanded OpenEXR chunk exceeds 64 MiB.");
        }

        var maximumWidth = Math.Min(grid.Size.Width, grid.BlockSize.Width);
        var maximumHeight = Math.Min(grid.Size.Height, grid.BlockSize.Height);
        var maximumLength = (int)Math.Min((long)maximumWidth * maximumHeight * header.Channels.BytesPerPixel, MaximumCompressedChunkBytes);
        scratch ??= ArrayPool<byte>.Shared.Rent(maximumLength * sizeof(ushort));
        var transformed = scratch.AsSpan(0, (int)rawLength);
        var output = scratch.AsSpan((int)rawLength, (int)rawLength);
        OpenExrPackedChunk.Expand(packed, header.Compression, transformed, output, ref zlib, cancellationToken);
        return output;
    }
}
