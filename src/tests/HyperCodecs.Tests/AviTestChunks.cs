// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Builds the RIFF chunks of AVI files for tests, laid out as the AVI and OpenDML specifications describe them.</summary>
internal static class AviTestChunks
{
    /// <summary>The bytes of a chunk header.</summary>
    private const int HeaderLength = 8;

    /// <summary>The bytes of an AVISTREAMHEADER.</summary>
    private const int StreamHeaderLength = 56;

    /// <summary>The bytes of a BITMAPINFOHEADER.</summary>
    private const int BitmapHeaderLength = 40;

    /// <summary>The bytes of a WAVEFORMATEX before its extra bytes.</summary>
    private const int WaveFormatLength = 18;

    /// <summary>The bytes of an AVISTDINDEX header after its chunk header.</summary>
    private const int StandardHeaderLength = 24;

    /// <summary>The bytes of an AVIOLDINDEX entry.</summary>
    private const int LegacyEntryLength = 16;

    /// <summary>The bytes of an AVISTDINDEX entry.</summary>
    private const int StandardEntryLength = 8;

    /// <summary>The 32-bit words in an AVISTDINDEX entry.</summary>
    private const int StandardEntryWords = 2;

    /// <summary>The index type of an index of chunks, AVI_INDEX_OF_CHUNKS.</summary>
    private const byte IndexOfChunks = 1;

    /// <summary>The offset of the handler code in a stream header.</summary>
    private const int HandlerField = 4;

    /// <summary>The offset of the scale in a stream header.</summary>
    private const int ScaleField = 20;

    /// <summary>The offset of the rate in a stream header.</summary>
    private const int RateField = 24;

    /// <summary>The offset of the start in a stream header.</summary>
    private const int StartField = 28;

    /// <summary>The offset of the sample size in a stream header.</summary>
    private const int SampleSizeField = 44;

    /// <summary>The offset of the width in a BITMAPINFOHEADER.</summary>
    private const int WidthField = 4;

    /// <summary>The offset of the height in a BITMAPINFOHEADER.</summary>
    private const int HeightField = 8;

    /// <summary>The offset of the planes in a BITMAPINFOHEADER.</summary>
    private const int PlanesField = 12;

    /// <summary>The offset of the compression code in a BITMAPINFOHEADER.</summary>
    private const int CompressionField = 16;

    /// <summary>The offset of the channels in a WAVEFORMATEX.</summary>
    private const int ChannelsField = 2;

    /// <summary>The offset of the sample rate in a WAVEFORMATEX.</summary>
    private const int SampleRateField = 4;

    /// <summary>The offset of the block alignment in a WAVEFORMATEX.</summary>
    private const int BlockAlignField = 12;

    /// <summary>The offset of the bits per sample in a WAVEFORMATEX.</summary>
    private const int BitsField = 14;

    /// <summary>The offset of the extra byte count in a WAVEFORMATEX.</summary>
    private const int ExtraLengthField = 16;

    /// <summary>The offset of the entries in use in an AVISTDINDEX header.</summary>
    private const int EntriesField = 4;

    /// <summary>The offset of the indexed chunk code in an AVISTDINDEX header.</summary>
    private const int ChunkIdentifierField = 8;

    /// <summary>The offset of the index type in an AVISTDINDEX header.</summary>
    private const int IndexTypeField = 3;

    /// <summary>The offset of the flags in an AVIOLDINDEX entry.</summary>
    private const int LegacyFlagsField = 4;

    /// <summary>The offset of the size in an AVIOLDINDEX entry.</summary>
    private const int LegacySizeField = 12;

    /// <summary>Builds a chunk, padded to an even length.</summary>
    /// <param name="identifier">The four-character code.</param>
    /// <param name="data">The data.</param>
    /// <returns>The chunk.</returns>
    internal static byte[] Chunk(string identifier, ReadOnlySpan<byte> data) => Chunk(identifier, (uint)data.Length, data);

    /// <summary>Builds a chunk whose header claims a length of the caller's choosing, padded to an even length.</summary>
    /// <param name="identifier">The four-character code.</param>
    /// <param name="length">The length the header claims.</param>
    /// <param name="data">The data written after the header.</param>
    /// <returns>The chunk.</returns>
    internal static byte[] Chunk(string identifier, uint length, ReadOnlySpan<byte> data)
    {
        var chunk = new byte[HeaderLength + data.Length + (data.Length & 1)];
        _ = Encoding.ASCII.GetBytes(identifier, chunk);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(sizeof(uint)), length);
        data.CopyTo(chunk.AsSpan(HeaderLength));
        return chunk;
    }

    /// <summary>Builds a list chunk.</summary>
    /// <param name="type">The list type.</param>
    /// <param name="children">The chunks the list holds.</param>
    /// <returns>The list.</returns>
    internal static byte[] List(string type, params byte[][] children) => Container("LIST", type, children);

    /// <summary>Builds a RIFF segment.</summary>
    /// <param name="form">The form, "AVI " or "AVIX".</param>
    /// <param name="children">The chunks the segment holds.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Riff(string form, params byte[][] children) => Container("RIFF", form, children);

    /// <summary>Joins byte arrays.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The parts one after another.</returns>
    internal static byte[] Join(params byte[][] parts)
    {
        var joined = new List<byte>();
        foreach (var part in parts)
        {
            joined.AddRange(part);
        }

        return [.. joined];
    }

    /// <summary>Builds a stream header chunk.</summary>
    /// <param name="type">The stream type, such as "vids" or "auds".</param>
    /// <param name="handler">The handler code.</param>
    /// <param name="clock">The scale, rate, start and sample size.</param>
    /// <returns>The "strh" chunk.</returns>
    internal static byte[] StreamHeader(string type, string handler, AviTestClock clock)
    {
        var header = new byte[StreamHeaderLength];
        _ = Encoding.ASCII.GetBytes(type, header);
        _ = Encoding.ASCII.GetBytes(handler, header.AsSpan(HandlerField));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(ScaleField), clock.Scale);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(RateField), clock.Rate);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(StartField), clock.Start);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(SampleSizeField), clock.SampleSize);
        return Chunk("strh", header);
    }

    /// <summary>Builds a video format chunk.</summary>
    /// <param name="compression">The compression code.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height; negative for rows stored top first.</param>
    /// <param name="extra">The bytes after the header.</param>
    /// <returns>The "strf" chunk.</returns>
    internal static byte[] BitmapFormat(string compression, int width, int height, ReadOnlySpan<byte> extra)
    {
        var format = new byte[BitmapHeaderLength + extra.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(format, (uint)format.Length);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(WidthField), width);
        BinaryPrimitives.WriteInt32LittleEndian(format.AsSpan(HeightField), height);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(PlanesField), 1);
        _ = Encoding.ASCII.GetBytes(compression, format.AsSpan(CompressionField));
        extra.CopyTo(format.AsSpan(BitmapHeaderLength));
        return Chunk("strf", format);
    }

    /// <summary>Builds a sound format chunk.</summary>
    /// <param name="sound">The format fields.</param>
    /// <param name="extra">The extra bytes.</param>
    /// <returns>The "strf" chunk.</returns>
    internal static byte[] WaveFormat(AviTestSound sound, ReadOnlySpan<byte> extra)
    {
        var format = new byte[WaveFormatLength + extra.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(format, sound.Tag);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(ChannelsField), sound.Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(SampleRateField), sound.SampleRate);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(BlockAlignField), sound.BlockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(BitsField), sound.Bits);
        BinaryPrimitives.WriteUInt16LittleEndian(format.AsSpan(ExtraLengthField), (ushort)extra.Length);
        extra.CopyTo(format.AsSpan(WaveFormatLength));
        return Chunk("strf", format);
    }

    /// <summary>Builds an original index.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The "idx1" chunk.</returns>
    internal static byte[] LegacyIndex(params AviTestIndexEntry[] entries)
    {
        var data = new byte[entries.Length * LegacyEntryLength];
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = data.AsSpan(index * LegacyEntryLength);
            _ = Encoding.ASCII.GetBytes(entries[index].Identifier, entry);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[LegacyFlagsField..], entries[index].Flags);
            BinaryPrimitives.WriteUInt32LittleEndian(entry[LegacySizeField..], entries[index].Size);
        }

        return Chunk("idx1", data);
    }

    /// <summary>Builds an OpenDML standard index.</summary>
    /// <param name="index">The index fields.</param>
    /// <param name="sizes">The size of each entry, with the top bit set for a chunk that is not a key frame.</param>
    /// <returns>The "ix##" chunk.</returns>
    internal static byte[] StandardIndex(AviTestStandardIndex index, params uint[] sizes)
    {
        var entryLength = index.EntryWords * sizeof(uint);
        var data = new byte[StandardHeaderLength + (sizes.Length * entryLength)];
        BinaryPrimitives.WriteUInt16LittleEndian(data, index.EntryWords);
        data[IndexTypeField] = index.IndexType;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(EntriesField), index.EntriesInUse);
        _ = Encoding.ASCII.GetBytes(index.ChunkIdentifier, data.AsSpan(ChunkIdentifierField));
        for (var entry = 0; entry < sizes.Length && entryLength >= StandardEntryLength; entry++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(StandardHeaderLength + (entry * entryLength) + sizeof(uint)), sizes[entry]);
        }

        return Chunk(index.Identifier, data);
    }

    /// <summary>Gets the fields of a plain standard index of a stream's chunks.</summary>
    /// <param name="stream">The two-digit stream number.</param>
    /// <param name="type">The chunk type, such as "dc".</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The fields.</returns>
    internal static AviTestStandardIndex StandardFields(string stream, string type, int entries) =>
        new($"ix{stream}", $"{stream}{type}", StandardEntryWords, IndexOfChunks, (uint)entries);

    /// <summary>Builds a list or RIFF segment.</summary>
    /// <param name="identifier">"LIST" or "RIFF".</param>
    /// <param name="type">The list type or form.</param>
    /// <param name="children">The chunks it holds.</param>
    /// <returns>The chunk.</returns>
    private static byte[] Container(string identifier, string type, byte[][] children) => Chunk(identifier, Join([Encoding.ASCII.GetBytes(type), .. children]));
}
