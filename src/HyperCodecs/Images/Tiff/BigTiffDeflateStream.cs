// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Streams Deflate strips and backfills a single BigTIFF directory.</summary>
internal static class BigTiffDeflateStream
{
    /// <summary>The four bytes carried forward if a block ends within a row.</summary>
    private const int PixelBytes = ImageSize.PixelBytes;

    /// <summary>The number of sample bytes compressed in one operation.</summary>
    private const int BlockBytes = TiffDeflateRaster.TargetStripBytes;

    /// <summary>The alignment of each BigTIFF strip and table.</summary>
    private const int Alignment = sizeof(ulong);

    /// <summary>The fixed directory space before the first strip.</summary>
    private const int MetadataBytes = BigTiffDirectoryWriter.DeflateMetadataBytes;

    /// <summary>Writes a BigTIFF using bounded raster buffers, including for rows wider than one block.</summary>
    /// <param name="pixels">The readable straight-alpha RGBA8 stream.</param>
    /// <param name="destination">The writable seekable stream.</param>
    /// <param name="size">The dimensions.</param>
    /// <param name="layout">The validated layout.</param>
    /// <param name="cancellationToken">Cancels input and output.</param>
    /// <returns>The pending write.</returns>
    internal static async ValueTask WriteAsync(Stream pixels, Stream destination, ImageSize size, BigTiffStripLayout layout, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(BlockBytes + PixelBytes + BlockBytes);
        ulong[]? lengths = null;
        try
        {
            lengths = ArrayPool<ulong>.Shared.Rent(layout.Count);
            var transfer = new Transfer(pixels, destination, buffer.AsMemory(0, BlockBytes + PixelBytes), buffer.AsMemory(BlockBytes + PixelBytes, BlockBytes));
            await WriteFileAsync(transfer, size, layout, lengths.AsMemory(0, layout.Count), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (lengths is not null)
            {
                ArrayPool<ulong>.Shared.Return(lengths);
            }

            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reserves the directory, emits the strips and tables, then backfills the directory.</summary>
    /// <param name="transfer">The streams and scratch space.</param>
    /// <param name="size">The dimensions.</param>
    /// <param name="layout">The verified strip layout.</param>
    /// <param name="lengths">The workspace for the strip byte counts.</param>
    /// <param name="cancellationToken">Cancels the write or the backfill.</param>
    /// <returns>The pending write.</returns>
    private static async ValueTask WriteFileAsync(Transfer transfer, ImageSize size, BigTiffStripLayout layout, Memory<ulong> lengths, CancellationToken cancellationToken)
    {
        var destination = transfer.Destination;
        var origin = destination.Position;
        var metadata = transfer.Predicted[..MetadataBytes];
        metadata.Span.Clear();
        await destination.WriteAsync(metadata, cancellationToken).ConfigureAwait(false);
        await WriteStripsAsync(transfer, origin, layout, lengths, cancellationToken).ConfigureAwait(false);

        var offsetSlot = (ulong)MetadataBytes;
        var lengthSlot = lengths.Span[0];
        if (layout.Count != 1)
        {
            offsetSlot = await AlignAsync(destination, origin, transfer.Predicted, cancellationToken).ConfigureAwait(false);
            lengthSlot = offsetSlot + layout.TableBytes;
            await WriteTableAsync(destination, lengths, transfer.Predicted, offsets: true, cancellationToken).ConfigureAwait(false);
            await WriteTableAsync(destination, lengths, transfer.Predicted, offsets: false, cancellationToken).ConfigureAwait(false);
        }

        BigTiffDirectoryWriter.WriteCompressed(metadata.Span, size, layout, offsetSlot, lengthSlot, TiffEncodingCompression.Deflate);
        var end = destination.Position;
        destination.Position = origin;
        try
        {
            await destination.WriteAsync(metadata, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            destination.Position = end;
        }
    }

    /// <summary>Writes a standalone zlib member for every strip.</summary>
    /// <param name="transfer">The streams and scratch space.</param>
    /// <param name="origin">The absolute stream position of the file header.</param>
    /// <param name="layout">The validated strip layout.</param>
    /// <param name="lengths">Receives the length of each member.</param>
    /// <param name="cancellationToken">Cancels reading, compression or output.</param>
    /// <returns>The strip write operation.</returns>
    private static async ValueTask WriteStripsAsync(Transfer transfer, long origin, BigTiffStripLayout layout, Memory<ulong> lengths, CancellationToken cancellationToken)
    {
        using var payload = new TiffStripPayload();
        using var encoder = ZlibMemberWriterSession.Open(payload);
        for (var strip = 0; strip < lengths.Length; strip++)
        {
            var offset = await AlignAsync(transfer.Destination, origin, transfer.Predicted, cancellationToken).ConfigureAwait(false);
            encoder.Begin();
            await WriteMemberAsync(transfer, new(layout.RowBytes, layout.ByteCount(strip)), encoder, payload, cancellationToken).ConfigureAwait(false);
            lengths.Span[strip] = (ulong)(transfer.Destination.Position - origin) - offset;
        }
    }

    /// <summary>Reads and predicts a strip in blocks before passing it to the member encoder.</summary>
    /// <param name="transfer">The input, output and scratch buffers.</param>
    /// <param name="extent">The number of source bytes per row and strip.</param>
    /// <param name="encoder">The active member encoder.</param>
    /// <param name="payload">The pending compressed output.</param>
    /// <param name="cancellationToken">Cancels reading, compression or output.</param>
    /// <returns>The pending member.</returns>
    private static async ValueTask WriteMemberAsync(Transfer transfer, MemberExtent extent, ZlibMemberWriterSession encoder, TiffStripPayload payload, CancellationToken cancellationToken)
    {
        for (ulong position = 0; position < extent.StripBytes;)
        {
            var count = (int)Math.Min(BlockBytes, extent.StripBytes - position);
            var raw = transfer.Raw.Slice(PixelBytes, count);
            await transfer.Pixels.ReadExactlyAsync(raw, cancellationToken).ConfigureAwait(false);
            var block = transfer.Predicted[..count];
            TiffDeflateRaster.Predict(transfer.Raw.Span, PixelBytes, (long)extent.RowBytes, (long)(position % extent.RowBytes), block.Span);
            raw.Span[^PixelBytes..].CopyTo(transfer.Raw.Span);
            position += (uint)count;
            encoder.Write(block.Span, position == extent.StripBytes, cancellationToken);
            await payload.DrainAsync(transfer.Destination, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Aligns the next big-format strip or array to eight bytes relative to the header.</summary>
    /// <param name="destination">The seekable output.</param>
    /// <param name="origin">The absolute header position.</param>
    /// <param name="scratch">Space for at most seven zero bytes.</param>
    /// <param name="cancellationToken">Cancels the padding write.</param>
    /// <returns>The aligned file-relative address.</returns>
    private static async ValueTask<ulong> AlignAsync(Stream destination, long origin, Memory<byte> scratch, CancellationToken cancellationToken)
    {
        var offset = destination.Position - origin;
        var padding = TiffDeflateRaster.Padding(offset, Alignment);
        if (padding != 0)
        {
            var zeroes = scratch[..padding];
            zeroes.Span.Clear();
            await destination.WriteAsync(zeroes, cancellationToken).ConfigureAwait(false);
        }

        return (ulong)(offset + padding);
    }

    /// <summary>Serializes a strip table in bounded writes.</summary>
    /// <param name="destination">The file to write.</param>
    /// <param name="lengths">The compressed strip byte counts.</param>
    /// <param name="scratch">The table write workspace.</param>
    /// <param name="offsets">Whether to write offsets instead of byte counts.</param>
    /// <param name="cancellationToken">Cancels between writes.</param>
    /// <returns>The pending table.</returns>
    private static async ValueTask WriteTableAsync(Stream destination, ReadOnlyMemory<ulong> lengths, Memory<byte> scratch, bool offsets, CancellationToken cancellationToken)
    {
        var offset = (ulong)MetadataBytes;
        while (!lengths.IsEmpty)
        {
            var count = Math.Min(lengths.Length, scratch.Length / Alignment);
            var block = scratch[..(count * Alignment)];
            offset = BigTiffCompressedStrips.WriteTableBlock(block.Span, lengths.Span[..count], offset, offsets);
            await destination.WriteAsync(block, cancellationToken).ConfigureAwait(false);
            lengths = lengths[count..];
        }
    }

    /// <summary>Holds the source, destination and two work buffers for one streamed image.</summary>
    /// <param name="Pixels">The readable pixel stream.</param>
    /// <param name="Destination">The seekable output.</param>
    /// <param name="Raw">One raw block and a leading previous pixel.</param>
    /// <param name="Predicted">The predicted block, reused for metadata between strips.</param>
    private readonly record struct Transfer(Stream Pixels, Stream Destination, Memory<byte> Raw, Memory<byte> Predicted);

    /// <summary>The number of uncompressed bytes to predict.</summary>
    /// <param name="RowBytes">Bytes in one row.</param>
    /// <param name="StripBytes">Bytes in the current strip.</param>
    private readonly record struct MemberExtent(ulong RowBytes, ulong StripBytes);
}
