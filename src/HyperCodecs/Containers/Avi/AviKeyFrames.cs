// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Avi;

/// <summary>Reads key frame flags from an AVI file's indexes.</summary>
/// <remarks>
/// OpenDML standard index chunks ("ix##", AVISTDINDEX) cover every segment, so they win when present; otherwise the original
/// "idx1" index (AVIOLDINDEX) is used. A standard index entry is a key frame unless the top bit of its size is set; an original
/// index entry is one when it has the AVIIF_KEYFRAME flag. A stream that no index names has only key frames.
/// </remarks>
internal static class AviKeyFrames
{
    /// <summary>The bytes of an original index entry: code, flags, offset and size.</summary>
    private const int LegacyEntryLength = 16;

    /// <summary>The offset of the flags in an original index entry.</summary>
    private const int LegacyFlagsField = 4;

    /// <summary>The AVIIF_KEYFRAME flag.</summary>
    private const uint LegacyKeyFrame = 0x10;

    /// <summary>The bytes of a standard index's header after its chunk header.</summary>
    private const int StandardHeaderLength = 24;

    /// <summary>The offset of the index type in a standard index header.</summary>
    private const int IndexTypeField = 3;

    /// <summary>The offset of the entries in use in a standard index header.</summary>
    private const int EntriesField = 4;

    /// <summary>The offset of the indexed chunk code in a standard index header.</summary>
    private const int ChunkIdentifierField = 8;

    /// <summary>AVI_INDEX_OF_CHUNKS, the index type of a standard index.</summary>
    private const int IndexOfChunks = 1;

    /// <summary>The bytes of the offset and size every standard index entry starts with.</summary>
    private const int StandardEntryLength = 8;

    /// <summary>The offset of the size in a standard index entry.</summary>
    private const int StandardSizeField = 4;

    /// <summary>The top bit of a standard index entry's size, set for a chunk that is not a key frame.</summary>
    private const uint NotKeyFrame = 0x8000_0000;

    /// <summary>The most entries read at once, which bounds the bytes held for a large index.</summary>
    private const int BatchEntries = 4_096;

    /// <summary>Marks the packets that are key frames.</summary>
    /// <param name="window">The file.</param>
    /// <param name="standard">The OpenDML standard index chunks.</param>
    /// <param name="legacy">The original index chunk, or <see langword="null"/>.</param>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="packets">The packets in file order.</param>
    internal static void Mark(FileWindow window, ReadOnlySpan<AviChunk> standard, AviChunk? legacy, ReadOnlySpan<AviStream> streams, Span<AviPacket> packets)
    {
        Span<int> counts = stackalloc int[AviHeaderReader.MostStreams << 1];
        Span<bool> indexed = stackalloc bool[AviHeaderReader.MostStreams];
        var marker = new AviKeyFrameMarker(streams, packets, counts, indexed);
        if (!standard.IsEmpty)
        {
            foreach (var chunk in standard)
            {
                ReadStandard(window, chunk, marker);
            }
        }
        else if (legacy is { } index)
        {
            ReadLegacy(window, index, marker);
        }

        marker.Finish();
    }

    /// <summary>Reads an original index.</summary>
    /// <param name="window">The file.</param>
    /// <param name="chunk">The "idx1" chunk.</param>
    /// <param name="marker">The matcher.</param>
    private static void ReadLegacy(FileWindow window, AviChunk chunk, AviKeyFrameMarker marker)
    {
        var remaining = (long)chunk.Length / LegacyEntryLength;
        for (var offset = chunk.Data; remaining > 0; offset += BatchEntries * LegacyEntryLength, remaining -= BatchEntries)
        {
            var wanted = (int)Math.Min(remaining, BatchEntries) * LegacyEntryLength;
            var entries = window.Get(offset, wanted);
            entries = entries[..(Math.Min(wanted, entries.Length) / LegacyEntryLength * LegacyEntryLength)];
            for (var entry = 0; entry < entries.Length; entry += LegacyEntryLength)
            {
                var flags = BinaryPrimitives.ReadUInt32LittleEndian(entries[(entry + LegacyFlagsField)..]);
                marker.Take(AviChunkIdentifiers.DataStreamOf(BinaryPrimitives.ReadUInt32LittleEndian(entries[entry..])), (flags & LegacyKeyFrame) != 0);
            }
        }
    }

    /// <summary>Reads an OpenDML standard index.</summary>
    /// <param name="window">The file.</param>
    /// <param name="chunk">The "ix##" chunk.</param>
    /// <param name="marker">The matcher.</param>
    private static void ReadStandard(FileWindow window, AviChunk chunk, AviKeyFrameMarker marker)
    {
        var header = window.Get(chunk.Data, StandardHeaderLength);
        if (chunk.Length < StandardHeaderLength || header.Length < StandardHeaderLength || header[IndexTypeField] != IndexOfChunks)
        {
            return;
        }

        var entryLength = BinaryPrimitives.ReadUInt16LittleEndian(header) * sizeof(uint);
        var number = AviChunkIdentifiers.DataStreamOf(BinaryPrimitives.ReadUInt32LittleEndian(header[ChunkIdentifierField..]));
        if (entryLength < StandardEntryLength || number < 0)
        {
            return;
        }

        var remaining = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(header[EntriesField..]), (chunk.Length - StandardHeaderLength) / entryLength);
        for (var offset = chunk.Data + StandardHeaderLength; remaining > 0; offset += (long)BatchEntries * entryLength, remaining -= Math.Min(remaining, BatchEntries))
        {
            var wanted = (int)Math.Min(remaining, BatchEntries) * entryLength;
            var entries = window.Get(offset, wanted);
            entries = entries[..(Math.Min(wanted, entries.Length) / entryLength * entryLength)];
            for (var entry = 0; entry < entries.Length; entry += entryLength)
            {
                var size = BinaryPrimitives.ReadUInt32LittleEndian(entries[(entry + StandardSizeField)..]);
                marker.Take(number, (size & NotKeyFrame) == 0);
            }
        }
    }
}
