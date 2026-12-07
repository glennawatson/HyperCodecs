// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers;

/// <summary>Reads the ds64 size chunk shared by RF64 and BW64.</summary>
internal static class WaveExtendedSizes
{
    /// <summary>The bytes in an overflow table row: a FOURCC and the 64-bit chunk size.</summary>
    private const int TableRowBytes = sizeof(uint) + sizeof(ulong);

    /// <summary>Reads the first chunk and bounds the data scan to the declared RIFF form.</summary>
    /// <param name="stream">The input at the first chunk header.</param>
    /// <param name="formSize">The size field from the RF64 header.</param>
    /// <param name="sizes">Receives the data size, form end, and location of ancillary size entries.</param>
    /// <returns>Whether a supported size chunk is present.</returns>
    internal static bool TryRead(Stream stream, uint formSize, out WaveRf64Sizes sizes)
    {
        var formBodyStart = stream.Position - sizeof(uint);
        Span<byte> prefix = stackalloc byte[WaveFileHeader.ChunkSize + WaveFileHeader.Size64Payload];
        sizes = default;
        if (stream.ReadAtLeast(prefix, prefix.Length, false) != prefix.Length || !prefix[..sizeof(uint)].SequenceEqual("ds64"u8))
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(prefix[WaveFileHeader.LengthOffset..]);
        var body = prefix[WaveFileHeader.ChunkSize..];
        var declared = formSize == uint.MaxValue ? BinaryPrimitives.ReadInt64LittleEndian(body) : formSize;
        var data = BinaryPrimitives.ReadInt64LittleEndian(body[WaveFileHeader.DataSize64Offset..]);
        var tableCount = BinaryPrimitives.ReadUInt32LittleEndian(body[WaveFileHeader.SizeTableCountOffset..]);
        if (!TryGetBounds(stream, length, tableCount, declared, formBodyStart, out var end) || data < 0)
        {
            return false;
        }

        sizes = new(end, data, stream.Position, tableCount);
        stream.Position += (long)length - WaveFileHeader.Size64Payload + (length & 1);
        return true;
    }

    /// <summary>Reads the size for a supplemental RF64 chunk with a sentinel size.</summary>
    /// <param name="stream">The input at the chunk payload.</param>
    /// <param name="sizes">The resolved form limits.</param>
    /// <param name="fourCc">The FOURCC of the chunk.</param>
    /// <param name="cursor">The table rows already consumed.</param>
    /// <returns>The size, or -1 if the table has no unused row for the identifier.</returns>
    internal static long ReadChunkSize(Stream stream, in WaveRf64Sizes sizes, uint fourCc, ref WaveExtendedSizesTableCursor cursor)
    {
        if (cursor.Next >= sizes.TableCount)
        {
            return -1;
        }

        var payload = stream.Position;
        var length = FindChunkSize(stream, sizes, fourCc, ref cursor);
        stream.Position = payload;
        return length;
    }

    /// <summary>Finds the next unused size for a matching FOURCC.</summary>
    /// <param name="stream">The underlying file.</param>
    /// <param name="sizes">The table bounds.</param>
    /// <param name="fourCc">The chunk identifier.</param>
    /// <param name="cursor">The consumed rows.</param>
    /// <returns>The size from the table, or -1 when absent.</returns>
    private static long FindChunkSize(Stream stream, in WaveRf64Sizes sizes, uint fourCc, ref WaveExtendedSizesTableCursor cursor)
    {
        stream.Position = sizes.TableStart + ((long)cursor.Next * TableRowBytes);
        Span<byte> row = stackalloc byte[TableRowBytes];
        for (var index = cursor.Next; index < sizes.TableCount; index++)
        {
            if (stream.ReadAtLeast(row, row.Length, false) != row.Length)
            {
                return -1;
            }

            if (BinaryPrimitives.ReadUInt32LittleEndian(row) != fourCc || cursor.Taken?.Contains(index) == true)
            {
                continue;
            }

            cursor = Consume(cursor, index);
            return BinaryPrimitives.ReadInt64LittleEndian(row[sizeof(uint)..]);
        }

        return -1;
    }

    /// <summary>Advances the first unread row without allocating for an in-order table.</summary>
    /// <param name="cursor">The current consumed rows.</param>
    /// <param name="index">The row being consumed.</param>
    /// <returns>The updated table position.</returns>
    private static WaveExtendedSizesTableCursor Consume(in WaveExtendedSizesTableCursor cursor, uint index)
    {
        if (index != cursor.Next)
        {
            var taken = cursor.Taken ?? [];
            _ = taken.Add(index);
            return cursor with { Taken = taken };
        }

        var next = index + 1;
        while (cursor.Taken?.Remove(next) == true)
        {
            next++;
        }

        return cursor with { Next = next };
    }

    /// <summary>Checks the declared RF64 size without overflowing stream offsets.</summary>
    /// <param name="stream">The input at the overflow table.</param>
    /// <param name="sizeChunk">The size of the complete ds64 body.</param>
    /// <param name="tableCount">The number of overflow entries.</param>
    /// <param name="declared">The 64-bit RIFF size.</param>
    /// <param name="formStart">The start offset corresponding to the RIFF size.</param>
    /// <param name="end">The bounded end offset.</param>
    /// <returns>Whether the header and table fit.</returns>
    private static bool TryGetBounds(Stream stream, uint sizeChunk, uint tableCount, long declared, long formStart, out long end)
    {
        end = formStart + Math.Clamp(declared, 0, stream.Length - formStart);
        var tableRoom = (long)sizeChunk - WaveFileHeader.Size64Payload;
        return tableRoom >= (long)tableCount * TableRowBytes && tableRoom + (sizeChunk & 1) <= end - stream.Position;
    }
}
