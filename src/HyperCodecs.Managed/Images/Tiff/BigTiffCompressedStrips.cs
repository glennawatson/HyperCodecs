// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes BigTIFF with aligned, independently compressed RGBA8 strips.</summary>
internal static class BigTiffCompressedStrips
{
    /// <summary>The width and alignment of BigTIFF strip offsets.</summary>
    private const int Alignment = sizeof(ulong);

    /// <summary>The maximum bytes requested in a table write.</summary>
    private const int TableBlockBytes = 8_192;

    /// <summary>Compresses each strip once, then writes the directory and staged strips.</summary>
    /// <param name="pixels">Top-down straight-alpha RGBA8.</param>
    /// <param name="size">The verified image dimensions.</param>
    /// <param name="destination">The forward-only output writer.</param>
    /// <param name="compression">Deflate or Zstandard.</param>
    /// <param name="cancellationToken">Cancels while compressing or writing.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, TiffEncodingCompression compression, CancellationToken cancellationToken)
    {
        var layout = BigTiffStripLayout.Create(size, TiffDeflateRaster.TargetStripBytes);
        var count = layout.Count;
        int[]? rented = null;
        Span<int> lengths = count <= TiffDeflateRaster.StackStripCount
            ? stackalloc int[TiffDeflateRaster.StackStripCount]
            : (rented = ArrayPool<int>.Shared.Rent(count));
        TiffStripBuffer pooledPayload = default;
        try
        {
            using var deflatePayload = compression == TiffEncodingCompression.Deflate ? new TiffStripPayload() : null;
            ref var payload = ref (deflatePayload is null ? ref pooledPayload : ref deflatePayload.Buffer);
            lengths = lengths[..count];
            if (deflatePayload is not null)
            {
                TiffDeflateRaster.Encode(pixels, new((int)layout.RowBytes, (int)layout.FullBytes, Alignment), lengths, deflatePayload, cancellationToken);
            }
            else
            {
                TiffZstandardRaster.Encode(pixels, (int)layout.FullBytes, Alignment, lengths, ref payload, cancellationToken);
            }

            WriteMetadata(destination, size, layout, lengths, compression, cancellationToken);
            payload.CopyTo(destination, cancellationToken);
        }
        finally
        {
            pooledPayload.Dispose();
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Serializes a block of byte counts or consecutive aligned addresses.</summary>
    /// <typeparam name="T">The strip length type.</typeparam>
    /// <param name="block">The destination for the entries.</param>
    /// <param name="lengths">The unpadded compressed strip lengths.</param>
    /// <param name="offset">The file-relative address of the first strip in the block.</param>
    /// <param name="offsets">Whether to write addresses instead of byte counts.</param>
    /// <returns>The file-relative address of the following strip.</returns>
    internal static ulong WriteTableBlock<T>(Span<byte> block, ReadOnlySpan<T> lengths, ulong offset, bool offsets)
        where T : IBinaryInteger<T>
    {
        foreach (var value in lengths)
        {
            var length = ulong.CreateChecked(value);
            BinaryPrimitives.WriteUInt64LittleEndian(block, offsets ? offset : length);
            offset += length + (ulong)TiffDeflateRaster.Padding((long)length, Alignment);
            block = block[Alignment..];
        }

        return offset;
    }

    /// <summary>Writes the directory and any out-of-line LONG8 arrays.</summary>
    /// <param name="destination">The final writer.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="layout">The geometry of the strips.</param>
    /// <param name="lengths">The compressed strip lengths without padding.</param>
    /// <param name="compression">The compression used for the strips.</param>
    /// <param name="cancellationToken">Cancels between writes.</param>
    private static void WriteMetadata(
        IBufferWriter<byte> destination,
        ImageSize size,
        BigTiffStripLayout layout,
        ReadOnlySpan<int> lengths,
        TiffEncodingCompression compression,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var metadataBytes = BigTiffDirectoryWriter.CompressedMetadataBytes(compression);
        var tableBytes = layout.TableBytes;
        var lengthSlot = tableBytes == 0 ? (ulong)lengths[0] : (ulong)metadataBytes + tableBytes;
        BigTiffDirectoryWriter.WriteCompressed(destination.GetSpan(metadataBytes), size, layout, (ulong)metadataBytes, lengthSlot, compression);
        destination.Advance(metadataBytes);
        if (tableBytes == 0)
        {
            return;
        }

        var start = (ulong)metadataBytes + tableBytes + tableBytes;
        WriteTable(destination, lengths, start, offsets: true, cancellationToken);
        WriteTable(destination, lengths, start, offsets: false, cancellationToken);
    }

    /// <summary>Writes a strip table in bounded blocks.</summary>
    /// <param name="destination">The encoded output.</param>
    /// <param name="lengths">The compressed lengths.</param>
    /// <param name="offset">The file-relative address of the first strip.</param>
    /// <param name="offsets">Whether to write addresses instead of byte counts.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    private static void WriteTable(IBufferWriter<byte> destination, ReadOnlySpan<int> lengths, ulong offset, bool offsets, CancellationToken cancellationToken)
    {
        const int ValuesPerBlock = TableBlockBytes / Alignment;
        while (!lengths.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(lengths.Length, ValuesPerBlock);
            var bytes = count * Alignment;
            offset = WriteTableBlock(destination.GetSpan(bytes), lengths[..count], offset, offsets);
            destination.Advance(bytes);
            lengths = lengths[count..];
        }
    }
}
