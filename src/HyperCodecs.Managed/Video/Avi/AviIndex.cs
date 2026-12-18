// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Video.Avi;

/// <summary>Writes the AVI 1.0 index without retaining any per-frame offsets.</summary>
internal static class AviIndex
{
    /// <summary>The number of bytes in one AVIOLDINDEX entry.</summary>
    internal const int EntryLength = 16;

    /// <summary>The largest number of index entries requested in one output span.</summary>
    private const int EntriesPerBlock = 1024;

    /// <summary>The AVIIF_KEYFRAME entry flag.</summary>
    private const uint KeyFrame = 0x00000010;

    /// <summary>The offset of dwOffset within an AVIOLDINDEX entry.</summary>
    private const int OffsetField = 8;

    /// <summary>The offset of dwSize within an AVIOLDINDEX entry.</summary>
    private const int SizeField = 12;

    /// <summary>Appends the index for fixed-size, independently decodable frames.</summary>
    /// <param name="layout">The validated file layout.</param>
    /// <param name="destination">The output writer after the movi list.</param>
    /// <param name="cancellationToken">Cancels index output between blocks.</param>
    internal static void Write(in AviLayout layout, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AviHeaders.WriteChunkHeader(destination.GetSpan(AviHeaders.ChunkHeaderLength), "idx1"u8, layout.IndexLength);
        destination.Advance(AviHeaders.ChunkHeaderLength);

        // Microsoft AVIOLDINDEX, dwOffset: offsets are relative to the movi type tag.
        var offset = (uint)sizeof(uint);
        var remaining = layout.Count;
        while (remaining > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(remaining, EntriesPerBlock);
            var bytes = count * EntryLength;
            offset = WriteEntries(destination.GetSpan(bytes)[..bytes], layout, offset);
            destination.Advance(bytes);
            remaining -= count;
        }
    }

    /// <summary>Writes one block of index entries.</summary>
    /// <param name="entries">The exact output span of whole index entries.</param>
    /// <param name="layout">The validated file layout.</param>
    /// <param name="offset">The first frame's chunk offset from the movi tag.</param>
    /// <returns>The next chunk offset from the movi tag.</returns>
    private static uint WriteEntries(Span<byte> entries, in AviLayout layout, uint offset)
    {
        while (!entries.IsEmpty)
        {
            "00db"u8.CopyTo(entries);
            BinaryPrimitives.WriteUInt32LittleEndian(entries[sizeof(uint)..], KeyFrame);
            BinaryPrimitives.WriteUInt32LittleEndian(entries[OffsetField..], offset);
            BinaryPrimitives.WriteUInt32LittleEndian(entries[SizeField..], layout.FrameBytes);
            offset += layout.FrameChunkBytes;
            entries = entries[EntryLength..];
        }

        return offset;
    }
}
