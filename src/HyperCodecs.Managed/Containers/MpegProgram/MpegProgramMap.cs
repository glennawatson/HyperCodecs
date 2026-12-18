// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Reads the program stream map of ISO/IEC 13818-1, 2.5.4, which gives the stream type of each elementary stream.</summary>
internal static class MpegProgramMap
{
    /// <summary>The number of stream identifiers, which is the size of the table a map fills.</summary>
    internal const int StreamIdentifierCount = 256;

    /// <summary>The bytes before the descriptors of the program: flags, a marker byte and the descriptors' length.</summary>
    private const int ProgramHeaderLength = 4;

    /// <summary>The offset of the length of the program's descriptors, and of the length of a stream entry's descriptors.</summary>
    private const int DescriptorsLengthOffset = 2;

    /// <summary>The bytes of the length of the stream entries.</summary>
    private const int EntriesLengthSize = 2;

    /// <summary>The bytes of a stream entry before its descriptors: type, identifier and the descriptors' length.</summary>
    private const int EntryHeaderLength = 4;

    /// <summary>The flag that says the map is in force now, not the next one to come.</summary>
    private const byte CurrentFlag = 0x80;

    /// <summary>Reads the stream types a map lists.</summary>
    /// <param name="body">The bytes after the packet length: the map without its start code.</param>
    /// <param name="types">The table indexed by stream identifier that receives each listed stream's type; unlisted entries are left as they were.</param>
    internal static void ReadTypes(ReadOnlySpan<byte> body, Span<byte> types)
    {
        if (body.Length < ProgramHeaderLength + EntriesLengthSize || (body[0] & CurrentFlag) == 0)
        {
            return;
        }

        var descriptorsLength = BinaryPrimitives.ReadUInt16BigEndian(body[DescriptorsLengthOffset..]);
        var entriesLengthOffset = ProgramHeaderLength + descriptorsLength;
        if (body.Length < entriesLengthOffset + EntriesLengthSize)
        {
            return;
        }

        var entriesLength = BinaryPrimitives.ReadUInt16BigEndian(body[entriesLengthOffset..]);
        var entries = body[(entriesLengthOffset + EntriesLengthSize)..];
        ReadEntries(entries[..Math.Min(entriesLength, entries.Length)], types);
    }

    /// <summary>Reads the stream entries of a map.</summary>
    /// <param name="entries">The entries.</param>
    /// <param name="types">Receives each stream's type.</param>
    private static void ReadEntries(ReadOnlySpan<byte> entries, Span<byte> types)
    {
        while (entries.Length >= EntryHeaderLength)
        {
            types[entries[1]] = entries[0];
            var length = EntryHeaderLength + BinaryPrimitives.ReadUInt16BigEndian(entries[DescriptorsLengthOffset..]);
            entries = length < entries.Length ? entries[length..] : default;
        }
    }
}
