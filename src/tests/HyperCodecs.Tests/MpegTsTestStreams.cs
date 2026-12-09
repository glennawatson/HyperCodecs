// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds small MPEG transport streams: packets, program tables and packetized elementary stream packets, with the elementary data the tests give.</summary>
internal static class MpegTsTestStreams
{
    /// <summary>The packet identifier the tests give the program map table.</summary>
    internal const int MapPacketIdentifier = 0x1000;

    /// <summary>The packet identifier the tests give the first elementary stream.</summary>
    internal const int FirstPacketIdentifier = 0x100;

    /// <summary>The packet identifier the tests give the second elementary stream.</summary>
    internal const int SecondPacketIdentifier = 0x101;

    /// <summary>The stream identifier of the first video packetized elementary stream.</summary>
    internal const int VideoStreamIdentifier = 0xE0;

    /// <summary>The stream identifier of the first audio packetized elementary stream.</summary>
    internal const int AudioStreamIdentifier = 0xC0;

    /// <summary>The length of a transport packet.</summary>
    internal const int PacketSize = 188;

    /// <summary>The bytes of a transport packet header.</summary>
    private const int HeaderSize = 4;

    /// <summary>The most payload a packet without an adaptation field holds.</summary>
    private const int FullPayload = PacketSize - HeaderSize;

    /// <summary>The bytes of an adaptation field that carries only the random access flag: its length and its flags.</summary>
    private const int RandomAccessFieldLength = 2;

    /// <summary>The sync byte.</summary>
    private const byte SyncByte = 0x47;

    /// <summary>The flag of the second header byte that marks a payload start.</summary>
    private const byte StartFlag = 0x40;

    /// <summary>The control value of a packet with only a payload.</summary>
    private const byte PayloadOnly = 0x10;

    /// <summary>The control value of a packet with an adaptation field and a payload.</summary>
    private const byte AdaptationAndPayload = 0x30;

    /// <summary>The control value of a packet with only an adaptation field.</summary>
    private const byte AdaptationOnly = 0x20;

    /// <summary>The adaptation flag of a random access point.</summary>
    private const byte RandomAccessFlag = 0x40;

    /// <summary>The bits a byte holds.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes of a section's fixed fields after its length: identifier, version, section numbers.</summary>
    private const int SectionFixedLength = 5;

    /// <summary>The bytes in front of a section's fixed fields: the pointer field, the table identifier and the length.</summary>
    private const int SectionPrefixLength = 4;

    /// <summary>The offset in the fixed fields of the byte whose low bit says the section applies now.</summary>
    private const int CurrentFlagAt = 2;

    /// <summary>The bytes of a section's cyclic redundancy check.</summary>
    private const int CyclicRedundancyCheckLength = 4;

    /// <summary>The program number the tests give their program.</summary>
    private const int ProgramNumber = 1;

    /// <summary>The packet identifier of the network information table, which program 0 names.</summary>
    private const int NetworkPacketIdentifier = 0x10;

    /// <summary>The table identifier of a program association section.</summary>
    private const int AssociationTable = 0x00;

    /// <summary>The table identifier of a program map section.</summary>
    private const int MapTable = 0x02;

    /// <summary>The first byte of an MPEG-2 packetized elementary stream header's flags, with the data alignment bit.</summary>
    private const byte PacketizedElementaryStreamMarker = 0x84;

    /// <summary>The second flag byte when the header carries a presentation timestamp.</summary>
    private const byte PresentationTimestampFlag = 0x80;

    /// <summary>The marker bits of a timestamp's first byte when only the presentation time is present.</summary>
    private const byte PresentationTimestampPrefix = 0x21;

    /// <summary>The bytes of a timestamp.</summary>
    private const int TimestampLength = 5;

    /// <summary>The bits of a timestamp's top part.</summary>
    private const int TopShift = 30;

    /// <summary>The bits of a timestamp's middle part.</summary>
    private const int MiddleShift = 15;

    /// <summary>The mask of a timestamp's 15-bit parts.</summary>
    private const int PartMask = 0x7FFF;

    /// <summary>The mask of a timestamp's top part.</summary>
    private const int TopMask = 0x07;

    /// <summary>Gets the descriptor the tests put in every descriptor loop: a tag and an empty body.</summary>
    private static ReadOnlySpan<byte> Descriptor => [0x05, 0x00];

    /// <summary>Makes one transport packet, filling what the payload leaves with an adaptation field.</summary>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <param name="start">Whether a payload unit starts here.</param>
    /// <param name="payload">The payload, at most 184 bytes.</param>
    /// <param name="randomAccess">Whether to mark the packet as a random access point, which needs an adaptation field.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Packet(int packetIdentifier, bool start, ReadOnlySpan<byte> payload, bool randomAccess)
    {
        var packet = new byte[PacketSize];
        packet[0] = SyncByte;
        packet[1] = (byte)((start ? StartFlag : 0) | (packetIdentifier >> ByteBits));
        packet[2] = (byte)packetIdentifier;
        var payloadAt = PacketSize - payload.Length;
        if (payloadAt == HeaderSize && !randomAccess)
        {
            packet[HeaderSize - 1] = PayloadOnly;
        }
        else
        {
            packet[HeaderSize - 1] = payload.IsEmpty ? AdaptationOnly : AdaptationAndPayload;
            packet[HeaderSize] = (byte)(payloadAt - HeaderSize - 1);
            packet.AsSpan(HeaderSize + 1, payloadAt - HeaderSize - 1).Fill(byte.MaxValue);
            if (payloadAt > HeaderSize + 1)
            {
                packet[HeaderSize + 1] = randomAccess ? RandomAccessFlag : (byte)0;
            }
        }

        payload.CopyTo(packet.AsSpan(payloadAt));
        return packet;
    }

    /// <summary>Splits a packetized elementary stream packet over as many transport packets as it needs.</summary>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <param name="packetizedElementaryStream">The packetized elementary stream packet.</param>
    /// <param name="randomAccess">Whether to mark the first transport packet as a random access point.</param>
    /// <returns>The transport packets.</returns>
    internal static byte[] Split(int packetIdentifier, ReadOnlySpan<byte> packetizedElementaryStream, bool randomAccess) => Split(packetIdentifier, packetizedElementaryStream, randomAccess, true);

    /// <summary>Splits bytes that continue a packetized elementary stream packet over as many transport packets as they need, none of which starts a payload unit.</summary>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <param name="data">The bytes.</param>
    /// <returns>The transport packets.</returns>
    internal static byte[] Continue(int packetIdentifier, ReadOnlySpan<byte> data) => Split(packetIdentifier, data, false, false);

    /// <summary>Makes a packetized elementary stream packet with an MPEG-2 header.</summary>
    /// <param name="streamIdentifier">The stream identifier.</param>
    /// <param name="presentationTimestamp">The 90 kHz presentation time, or <see langword="null"/> for none.</param>
    /// <param name="data">The elementary stream bytes.</param>
    /// <returns>The packetized elementary stream packet, with a length of 0, which means unbounded.</returns>
    internal static byte[] PacketizedElementaryStream(int streamIdentifier, long? presentationTimestamp, ReadOnlySpan<byte> data)
    {
        var header = new List<byte> { 0, 0, 1, (byte)streamIdentifier, 0, 0, PacketizedElementaryStreamMarker };
        if (presentationTimestamp is { } time)
        {
            header.Add(PresentationTimestampFlag);
            header.Add(TimestampLength);
            header.Add((byte)(PresentationTimestampPrefix | (int)(((time >> TopShift) & TopMask) << 1)));
            var middle = (int)((time >> MiddleShift) & PartMask);
            header.Add((byte)(middle >> (ByteBits - 1)));
            header.Add((byte)((middle << 1) | 1));
            var low = (int)(time & PartMask);
            header.Add((byte)(low >> (ByteBits - 1)));
            header.Add((byte)((low << 1) | 1));
        }
        else
        {
            header.Add(0);
            header.Add(0);
        }

        header.AddRange(data);
        return [.. header];
    }

    /// <summary>Makes the program association table packet, listing the network table first and then the program.</summary>
    /// <returns>The packet.</returns>
    internal static byte[] Association() =>
        Packet(
            0,
            true,
            Section(
                AssociationTable,
                [0, 0, (byte)(NetworkPacketIdentifier >> ByteBits), NetworkPacketIdentifier, 0, ProgramNumber, (byte)(MapPacketIdentifier >> ByteBits), MapPacketIdentifier & byte.MaxValue]),
            false);

    /// <summary>Makes the program map table packet, with a descriptor for the program and for each stream.</summary>
    /// <param name="streams">The streams.</param>
    /// <returns>The packet.</returns>
    internal static byte[] Map(params MpegTsTestStream[] streams)
    {
        var body = new List<byte> { (byte)(FirstPacketIdentifier >> ByteBits), FirstPacketIdentifier & byte.MaxValue, 0, (byte)Descriptor.Length };
        body.AddRange(Descriptor);
        foreach (var stream in streams)
        {
            body.Add((byte)stream.StreamType);
            body.Add((byte)(stream.PacketIdentifier >> ByteBits));
            body.Add((byte)stream.PacketIdentifier);
            body.Add(0);
            body.Add((byte)Descriptor.Length);
            body.AddRange(Descriptor);
        }

        return Packet(MapPacketIdentifier, true, Section(MapTable, [.. body]), false);
    }

    /// <summary>Makes a section with a pointer field in front, as it starts a packet's payload.</summary>
    /// <param name="tableIdentifier">The table identifier.</param>
    /// <param name="body">The section's entries.</param>
    /// <returns>The pointer field and the section, with a zero cyclic redundancy check, which readers do not check.</returns>
    internal static byte[] Section(int tableIdentifier, ReadOnlySpan<byte> body)
    {
        var length = SectionFixedLength + body.Length + CyclicRedundancyCheckLength;
        var section = new byte[SectionPrefixLength + length];
        section[1] = (byte)tableIdentifier;
        section[2] = (byte)(length >> ByteBits);
        section[3] = (byte)length;
        section[SectionPrefixLength + CurrentFlagAt] = 1;
        body.CopyTo(section.AsSpan(SectionPrefixLength + SectionFixedLength));
        return section;
    }

    /// <summary>Joins packets into a file.</summary>
    /// <param name="parts">The packets, or runs of them.</param>
    /// <returns>The file.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Gets the packets of one track of a fixture, as the container reads them.</summary>
    /// <param name="fixture">The fixture name, without its extension.</param>
    /// <param name="track">The track.</param>
    /// <returns>Each packet's bytes, in order.</returns>
    internal static List<byte[]> TrackPackets(string fixture, int track)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{fixture}.ts")));
        var packets = new List<byte[]>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == track)
            {
                packets.Add(packet.Data.ToArray());
            }
        }

        return packets;
    }

    /// <summary>Splits bytes over as many transport packets as they need.</summary>
    /// <param name="packetIdentifier">The packet identifier.</param>
    /// <param name="packetizedElementaryStream">The bytes.</param>
    /// <param name="randomAccess">Whether to mark the first transport packet as a random access point.</param>
    /// <param name="start">Whether the first transport packet starts a payload unit.</param>
    /// <returns>The transport packets.</returns>
    private static byte[] Split(int packetIdentifier, ReadOnlySpan<byte> packetizedElementaryStream, bool randomAccess, bool start)
    {
        var output = new List<byte>();
        var first = start;
        while (!packetizedElementaryStream.IsEmpty)
        {
            // The random access flag needs two adaptation bytes, so the first packet then holds two fewer payload bytes.
            var room = first && randomAccess ? FullPayload - RandomAccessFieldLength : FullPayload;
            var take = Math.Min(room, packetizedElementaryStream.Length);
            output.AddRange(Packet(packetIdentifier, first, packetizedElementaryStream[..take], first && randomAccess));
            packetizedElementaryStream = packetizedElementaryStream[take..];
            first = false;
        }

        return [.. output];
    }
}
