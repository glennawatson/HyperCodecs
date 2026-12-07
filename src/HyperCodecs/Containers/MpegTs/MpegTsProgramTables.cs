// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Writes the fixed program association and program map tables, H.222.0 §2.4.4.</summary>
internal static class MpegTsProgramTables
{
    /// <summary>The program association table PID assigned by H.222.0.</summary>
    private const int AssociationPid = 0;

    /// <summary>The program map table PID for the sole program.</summary>
    private const int MapPid = 0x1000;

    /// <summary>The reserved bits that precede a 13-bit PID in a PSI section.</summary>
    private const int PidReservedBits = 0xE000;

    /// <summary>The high byte of a two-byte encoded PID.</summary>
    private const int ByteBits = 8;

    /// <summary>The generator polynomial of the H.222.0 Annex A CRC.</summary>
    private const uint Polynomial = 0x04C11DB7;

    /// <summary>The index of the high bit in the nonreflected CRC register.</summary>
    private const int HighCrcBit = 31;

    /// <summary>The immutable association packet with zero continuity.</summary>
    private static readonly byte[] AssociationPacket = CreatePacket(
        AssociationPid,
        [
        0x00, 0xB0, 0x0D, // PAT and section length.
        0x00, 0x01, 0xC1, 0x00, 0x00, // TS identifier 1, current version 0, one section.
        0x00, 0x01, (PidReservedBits | MapPid) >> ByteBits, MapPid & byte.MaxValue, // Program 1 and its PMT PID.
    ]);

    /// <summary>The immutable map packet with zero continuity.</summary>
    private static readonly byte[] MapPacket = CreatePacket(
        MapPid,
        [
        0x02, 0xB0, 0x16, // PMT and section length.
        0x00, 0x01, 0xC1, 0x00, 0x00, // Program 1, current version 0, one section.
        (PidReservedBits | MpegTsPackets.VideoPid) >> ByteBits, MpegTsPackets.VideoPid & byte.MaxValue, 0xF0, 0x00, // PCR PID; no program descriptors.
        0x1B, (PidReservedBits | MpegTsPackets.VideoPid) >> ByteBits, MpegTsPackets.VideoPid & byte.MaxValue, 0xF0, 0x04, // AVC and four ES descriptor bytes.
        0x2A, 0x02, 0x7E, 0x1F, // AVC timing/HRD descriptor: leak model and no declared picture cadence (§2.6.66).
    ]);

    /// <summary>Writes an association packet followed by its program map packet.</summary>
    /// <param name="destination">The output packet writer.</param>
    /// <param name="continuity">The next continuity counter for both tables.</param>
    internal static void Write(IBufferWriter<byte> destination, int continuity)
    {
        WritePacket(AssociationPacket, destination, continuity);
        WritePacket(MapPacket, destination, continuity);
    }

    /// <summary>Copies a cached table packet and sets its per-PID counter.</summary>
    /// <param name="template">A complete packet with a zero continuity counter.</param>
    /// <param name="destination">The output packet writer.</param>
    /// <param name="continuity">The next continuity counter for the packet's PID.</param>
    private static void WritePacket(ReadOnlySpan<byte> template, IBufferWriter<byte> destination, int continuity)
    {
        var packet = destination.GetSpan(MpegTsPackets.PacketSize);
        template.CopyTo(packet);
        packet[MpegTsPackets.ControlOffset] |= (byte)continuity;
        destination.Advance(MpegTsPackets.PacketSize);
    }

    /// <summary>Builds a packet with a zero pointer field, validated section checksum and table stuffing.</summary>
    /// <param name="pid">The table's PID.</param>
    /// <param name="section">The PSI section bytes before its CRC.</param>
    /// <returns>A complete immutable template packet.</returns>
    private static byte[] CreatePacket(int pid, ReadOnlySpan<byte> section)
    {
        var packet = new byte[MpegTsPackets.PacketSize];
        MpegTsPackets.WriteHeader(packet, pid, start: true, MpegTsPackets.PayloadOnly, 0);
        const int sectionOffset = MpegTsPackets.HeaderSize + 1;
        section.CopyTo(packet.AsSpan(sectionOffset));
        var checksumOffset = sectionOffset + section.Length;
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(checksumOffset), ComputeCrc(section));
        packet.AsSpan(checksumOffset + sizeof(uint)).Fill(byte.MaxValue);
        return packet;
    }

    /// <summary>Computes the nonreflected MPEG-2 CRC-32 defined by H.222.0 Annex A.</summary>
    /// <param name="section">The bytes between the table identifier and the checksum.</param>
    /// <returns>The CRC with no final XOR.</returns>
    private static uint ComputeCrc(ReadOnlySpan<byte> section)
    {
        var crc = uint.MaxValue;
        foreach (var value in section)
        {
            crc ^= (uint)value << ((sizeof(uint) - 1) * ByteBits);
            for (var bit = 0; bit < ByteBits; bit++)
            {
                crc = (crc << 1) ^ ((crc >> HighCrcBit) == 0 ? 0 : Polynomial);
            }
        }

        return crc;
    }
}
