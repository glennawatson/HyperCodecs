// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads the simple index object and the index object that follow an ASF file's data object.</summary>
internal static class AsfIndexReader
{
    /// <summary>The entry value that marks a step with no packet.</summary>
    private const uint NoEntry = uint.MaxValue;

    /// <summary>The 100 nanosecond units in a second.</summary>
    private const double UnitsPerSecond = 10_000_000;

    /// <summary>The milliseconds in a second.</summary>
    private const double MillisecondsPerSecond = 1000;

    /// <summary>The bytes of a simple index object before its entries.</summary>
    private const int SimpleLength = 56;

    /// <summary>The bytes of a simple index entry: a packet number and a packet count.</summary>
    private const int SimpleEntryLength = 6;

    /// <summary>The bytes of the simple index object's fields from the time interval to the entry count.</summary>
    private const int SimpleFieldsLength = 16;

    /// <summary>The offset in the simple index object's data of the time interval, after the file identifier.</summary>
    private const int SimpleIntervalField = 16;

    /// <summary>The offset in the simple index object's data of the entry count.</summary>
    private const int SimpleCountField = 28;

    /// <summary>The offset in the simple index object's data of the first entry.</summary>
    private const int SimpleEntriesField = 32;

    /// <summary>The bytes of an index object before its specifiers.</summary>
    private const int FullLength = 34;

    /// <summary>The bytes of an index object's data before its specifiers.</summary>
    private const int FullFieldsLength = 10;

    /// <summary>The offset in the index object's data of the specifier count.</summary>
    private const int SpecifierCountField = 4;

    /// <summary>The offset in the index object's data of the block count.</summary>
    private const int BlockCountField = 6;

    /// <summary>The bytes of an index specifier: a stream number and an index type.</summary>
    private const int SpecifierLength = 4;

    /// <summary>The index type of the nearest past clean point, the key frame at or before a time.</summary>
    private const int CleanPointType = 3;

    /// <summary>The bytes of a block position.</summary>
    private const int PositionLength = sizeof(ulong);

    /// <summary>The largest block position taken, which keeps an offset from overflowing.</summary>
    private const ulong LargestPosition = long.MaxValue / 2;

    /// <summary>Finds the first index after the data object that gives key frame packets for the seek stream.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The file offset where the objects after the data object start.</param>
    /// <param name="dataStart">The file offset of the first data packet.</param>
    /// <param name="properties">The file properties.</param>
    /// <param name="seekStream">The stream number the index must cover.</param>
    /// <returns>The index, or <see langword="null"/> when the file has none this reader can use.</returns>
    internal static AsfSeekIndex? Read(FileWindow window, long offset, long dataStart, in AsfFileProperties properties, int seekStream)
    {
        var end = window.Length;
        for (var child = AsfObjectHeader.Read(window, offset, end); child is { } current && current.FitsWithin(end); child = AsfObjectHeader.Read(window, current.Next, end))
        {
            if (ReadObject(window, current, dataStart, properties, seekStream) is { } index)
            {
                return index;
            }
        }

        return null;
    }

    /// <summary>Reads an object after the data object when it is an index.</summary>
    /// <param name="window">The file.</param>
    /// <param name="header">The object.</param>
    /// <param name="dataStart">The file offset of the first data packet.</param>
    /// <param name="properties">The file properties.</param>
    /// <param name="seekStream">The stream number the index must cover.</param>
    /// <returns>The index, or <see langword="null"/> when the object is not an index this reader can use.</returns>
    private static AsfSeekIndex? ReadObject(FileWindow window, AsfObjectHeader header, long dataStart, in AsfFileProperties properties, int seekStream)
    {
        if (header.Identifier == AsfGuids.SimpleIndex)
        {
            return ReadSimple(window, header, dataStart, properties);
        }

        return header.Identifier == AsfGuids.Index ? ReadFull(window, header, dataStart, seekStream) : null;
    }

    /// <summary>Reads a simple index object, which indexes the first picture stream by packet number.</summary>
    /// <param name="window">The file.</param>
    /// <param name="header">The object.</param>
    /// <param name="dataStart">The file offset of the first data packet.</param>
    /// <param name="properties">The file properties; packet numbers turn into offsets only when every packet has the same size.</param>
    /// <returns>The index, or <see langword="null"/> when it cannot be used.</returns>
    private static AsfSeekIndex? ReadSimple(FileWindow window, AsfObjectHeader header, long dataStart, in AsfFileProperties properties)
    {
        if (!properties.HasFixedPacketSize || header.Size < SimpleLength)
        {
            return null;
        }

        var fields = window.Get(header.Data + SimpleIntervalField, SimpleFieldsLength);
        var interval = BinaryPrimitives.ReadUInt64LittleEndian(fields) / UnitsPerSecond;
        var declared = BinaryPrimitives.ReadUInt32LittleEndian(fields[(SimpleCountField - SimpleIntervalField)..]);
        if (interval <= 0)
        {
            return null;
        }

        var count = Math.Min(declared, (header.Size - SimpleLength) / SimpleEntryLength);
        var offsets = new ContainerPooledList<long>();
        for (var entry = 0L; entry < count; entry++)
        {
            var packet = BinaryPrimitives.ReadUInt32LittleEndian(window.Get(header.Data + SimpleEntriesField + (entry * SimpleEntryLength), SimpleEntryLength));
            offsets.Add(packet == NoEntry ? -1 : dataStart + (packet * (long)properties.MaximumPacketSize));
        }

        return new AsfSeekIndex(offsets, interval);
    }

    /// <summary>Reads an index object, taking the column that gives the key frame packet of the seek stream.</summary>
    /// <param name="window">The file.</param>
    /// <param name="header">The object.</param>
    /// <param name="dataStart">The file offset of the first data packet.</param>
    /// <param name="seekStream">The stream number the index must cover.</param>
    /// <returns>The index, or <see langword="null"/> when it cannot be used.</returns>
    private static AsfSeekIndex? ReadFull(FileWindow window, AsfObjectHeader header, long dataStart, int seekStream)
    {
        if (header.Size < FullLength)
        {
            return null;
        }

        var fields = window.Get(header.Data, FullFieldsLength);
        var interval = BinaryPrimitives.ReadUInt32LittleEndian(fields) / MillisecondsPerSecond;
        var specifierCount = BinaryPrimitives.ReadUInt16LittleEndian(fields[SpecifierCountField..]);
        var blockCount = BinaryPrimitives.ReadUInt32LittleEndian(fields[BlockCountField..]);
        var position = header.Data + FullFieldsLength;
        if (interval <= 0 || FindColumn(window, position, header.Next, specifierCount, seekStream) is not { } column)
        {
            return null;
        }

        position += (long)specifierCount * SpecifierLength;
        var offsets = new ContainerPooledList<long>();
        for (var block = 0U; block < blockCount && position >= 0; block++)
        {
            position = ReadBlock(window, position, header.Next, new(dataStart, specifierCount, column), offsets);
        }

        return new AsfSeekIndex(offsets, interval);
    }

    /// <summary>Finds the index specifier that covers a stream with clean point entries.</summary>
    /// <param name="window">The file.</param>
    /// <param name="position">The file offset of the first specifier.</param>
    /// <param name="end">The file offset the object ends at.</param>
    /// <param name="count">The specifiers the object declares.</param>
    /// <param name="stream">The stream number.</param>
    /// <returns>The column of the specifier, or <see langword="null"/> when none matches or the specifiers are cut short.</returns>
    private static int? FindColumn(FileWindow window, long position, long end, int count, int stream)
    {
        if (position + ((long)count * SpecifierLength) > end)
        {
            return null;
        }

        for (var column = 0; column < count; column++)
        {
            var specifier = window.Get(position + ((long)column * SpecifierLength), SpecifierLength);
            if (BinaryPrimitives.ReadUInt16LittleEndian(specifier) == stream && BinaryPrimitives.ReadUInt16LittleEndian(specifier[sizeof(ushort)..]) == CleanPointType)
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Reads one index block and adds the offsets of one column.</summary>
    /// <param name="window">The file.</param>
    /// <param name="position">The file offset of the block.</param>
    /// <param name="end">The file offset the object ends at.</param>
    /// <param name="layout">Where the data packets start and which of the specifiers' columns to take.</param>
    /// <param name="offsets">Receives the offsets.</param>
    /// <returns>The file offset of the next block, or -1 when the block is cut short.</returns>
    private static long ReadBlock(FileWindow window, long position, long end, in AsfIndexLayout layout, ContainerPooledList<long> offsets)
    {
        var prefix = sizeof(uint) + ((long)layout.SpecifierCount * PositionLength);
        if (position + prefix > end)
        {
            return -1;
        }

        var head = window.Get(position, (int)prefix);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(head);
        var basePosition = Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(head[(sizeof(uint) + (layout.Column * PositionLength))..]), LargestPosition);
        var entryLength = (long)layout.SpecifierCount * sizeof(uint);
        var entries = position + prefix;
        for (var entry = 0L; entry < count && entries + ((entry + 1) * entryLength) <= end; entry++)
        {
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(window.Get(entries + (entry * entryLength) + ((long)layout.Column * sizeof(uint)), sizeof(uint)));
            offsets.Add(offset == NoEntry ? -1 : layout.DataStart + (long)basePosition + offset);
        }

        return entries + (count * entryLength);
    }
}
