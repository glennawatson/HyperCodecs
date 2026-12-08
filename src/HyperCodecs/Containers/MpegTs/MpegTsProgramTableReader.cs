// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Reads the program association and program map tables of a transport stream (ISO/IEC 13818-1, 2.4.4).</summary>
internal static class MpegTsProgramTableReader
{
    /// <summary>The packet identifier of the program association table.</summary>
    internal const int AssociationPacketIdentifier = 0;

    /// <summary>The table identifier of a program association section.</summary>
    private const int AssociationTableIdentifier = 0x00;

    /// <summary>The table identifier of a program map section.</summary>
    private const int MapTableIdentifier = 0x02;

    /// <summary>The bytes of a section before its section length ends: the table identifier and the length.</summary>
    private const int SectionPrefixLength = 3;

    /// <summary>The offset of the first entry of either table, after the fixed section fields.</summary>
    private const int EntriesOffset = 8;

    /// <summary>The bytes of the cyclic redundancy check that ends every section.</summary>
    private const int CyclicRedundancyCheckLength = 4;

    /// <summary>The bytes of a program association entry.</summary>
    private const int AssociationEntryLength = 4;

    /// <summary>The offset in a program map section of the program information length.</summary>
    private const int ProgramInformationLengthOffset = 10;

    /// <summary>The offset in a program map section of the first byte after the program information length.</summary>
    private const int ProgramInformationOffset = 12;

    /// <summary>The bytes of a program map entry before its descriptors.</summary>
    private const int MapEntryLength = 5;

    /// <summary>The offset in a program map entry of the elementary stream information length.</summary>
    private const int StreamInformationLengthOffset = 3;

    /// <summary>The mask of a 12-bit length field.</summary>
    private const int LengthMask = 0x0FFF;

    /// <summary>The mask of a 13-bit packet identifier.</summary>
    private const int PacketIdentifierMask = 0x1FFF;

    /// <summary>Finds the program map table of the first program a program association section lists.</summary>
    /// <param name="payload">The payload of the packet that starts the section, beginning with its pointer field.</param>
    /// <returns>The packet identifier of the program map table, or -1 when the section is cut short, is another table, or lists no program.</returns>
    internal static int ReadMapPacketIdentifier(ReadOnlySpan<byte> payload)
    {
        var entries = Entries(payload, AssociationTableIdentifier, EntriesOffset);
        for (var position = 0; position + AssociationEntryLength <= entries.Length; position += AssociationEntryLength)
        {
            // Program number 0 gives the network information table, not a program.
            if (BinaryPrimitives.ReadUInt16BigEndian(entries[position..]) != 0)
            {
                return BinaryPrimitives.ReadUInt16BigEndian(entries[(position + sizeof(ushort))..]) & PacketIdentifierMask;
            }
        }

        return -1;
    }

    /// <summary>Lists the elementary streams of a program map section.</summary>
    /// <param name="payload">The payload of the packet that starts the section, beginning with its pointer field.</param>
    /// <param name="streams">Receives the streams; streams past its length are left out.</param>
    /// <returns>The streams written, or -1 when the section is cut short or is another table.</returns>
    internal static int ReadStreams(ReadOnlySpan<byte> payload, Span<MpegTsElementaryStream> streams)
    {
        var section = Section(payload, MapTableIdentifier);
        if (section.Length < ProgramInformationOffset + CyclicRedundancyCheckLength)
        {
            return -1;
        }

        var end = section.Length - CyclicRedundancyCheckLength;
        var position = ProgramInformationOffset + (BinaryPrimitives.ReadUInt16BigEndian(section[ProgramInformationLengthOffset..]) & LengthMask);
        var count = 0;
        while (position + MapEntryLength <= end && count < streams.Length)
        {
            var packetIdentifier = BinaryPrimitives.ReadUInt16BigEndian(section[(position + 1)..]) & PacketIdentifierMask;
            streams[count] = new(packetIdentifier, section[position]);
            count++;
            position += MapEntryLength + (BinaryPrimitives.ReadUInt16BigEndian(section[(position + StreamInformationLengthOffset)..]) & LengthMask);
        }

        return count;
    }

    /// <summary>Gets the entries of a section, between its fixed fields and its cyclic redundancy check.</summary>
    /// <param name="payload">The payload, beginning with its pointer field.</param>
    /// <param name="tableIdentifier">The table the section must be.</param>
    /// <param name="entriesOffset">The offset of the first entry in the section.</param>
    /// <returns>The entries, or nothing when the section is cut short or is another table.</returns>
    private static ReadOnlySpan<byte> Entries(ReadOnlySpan<byte> payload, int tableIdentifier, int entriesOffset)
    {
        var section = Section(payload, tableIdentifier);
        return section.Length < entriesOffset + CyclicRedundancyCheckLength ? default : section[entriesOffset..^CyclicRedundancyCheckLength];
    }

    /// <summary>Finds a whole section in a payload.</summary>
    /// <param name="payload">The payload, beginning with its pointer field.</param>
    /// <param name="tableIdentifier">The table the section must be.</param>
    /// <returns>The section from its table identifier to the end of its cyclic redundancy check, or nothing when it is cut short or is another table.</returns>
    private static ReadOnlySpan<byte> Section(ReadOnlySpan<byte> payload, int tableIdentifier)
    {
        if (payload.IsEmpty)
        {
            return default;
        }

        var start = 1 + payload[0];
        if (start + SectionPrefixLength > payload.Length || payload[start] != tableIdentifier)
        {
            return default;
        }

        var length = SectionPrefixLength + (BinaryPrimitives.ReadUInt16BigEndian(payload[(start + 1)..]) & LengthMask);
        return length > payload.Length - start ? default : payload.Slice(start, length);
    }
}
