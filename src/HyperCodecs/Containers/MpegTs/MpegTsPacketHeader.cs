// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegTs;

/// <summary>The fields of one transport stream packet's header that a reader needs.</summary>
/// <param name="PacketIdentifier">The packet identifier, which names the stream the packet carries.</param>
/// <param name="PayloadStart">Whether a packetized elementary stream packet or a table section starts in this packet's payload.</param>
/// <param name="PayloadOffset">The offset of the payload in the packet; the packet length when it carries no payload.</param>
/// <param name="RandomAccess">Whether the adaptation field marks the packet as a point where decoding can start.</param>
internal readonly record struct MpegTsPacketHeader(int PacketIdentifier, bool PayloadStart, int PayloadOffset, bool RandomAccess)
{
    /// <summary>The byte every transport stream packet starts with.</summary>
    internal const byte SyncByte = 0x47;

    /// <summary>The bit of the second byte that marks the start of a payload unit.</summary>
    private const byte PayloadStartFlag = 0x40;

    /// <summary>The mask of the high bits of the packet identifier in the second byte.</summary>
    private const int PacketIdentifierHighMask = 0x1F;

    /// <summary>The bits the high part of the packet identifier is shifted by.</summary>
    private const int ByteBits = 8;

    /// <summary>The offset of the byte that holds the adaptation field control.</summary>
    private const int ControlOffset = 3;

    /// <summary>The bit of the control byte that says an adaptation field follows the header.</summary>
    private const byte AdaptationFlag = 0x20;

    /// <summary>The bit of the control byte that says the packet carries a payload.</summary>
    private const byte PayloadFlag = 0x10;

    /// <summary>The offset of the adaptation field's length.</summary>
    private const int AdaptationLengthOffset = MpegTsPackets.HeaderSize;

    /// <summary>The offset of the adaptation field's flags.</summary>
    private const int AdaptationFlagsOffset = AdaptationLengthOffset + 1;

    /// <summary>The adaptation flag that marks a random access point.</summary>
    private const byte RandomAccessFlag = 0x40;

    /// <summary>Reads the header of a whole transport stream packet.</summary>
    /// <param name="packet">The packet's bytes.</param>
    /// <param name="header">Receives the header.</param>
    /// <returns><see langword="false"/> when the packet is short, does not start with the sync byte, or has an adaptation field longer than the packet.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> packet, out MpegTsPacketHeader header)
    {
        header = default;
        if (packet.Length < MpegTsPackets.PacketSize || packet[0] != SyncByte)
        {
            return false;
        }

        var packetIdentifier = ((packet[1] & PacketIdentifierHighMask) << ByteBits) | packet[2];
        var control = packet[ControlOffset];
        var payloadOffset = MpegTsPackets.HeaderSize;
        var randomAccess = false;
        if ((control & AdaptationFlag) != 0)
        {
            var adaptationLength = packet[AdaptationLengthOffset];
            payloadOffset = AdaptationFlagsOffset + adaptationLength;
            if (payloadOffset > MpegTsPackets.PacketSize)
            {
                return false;
            }

            randomAccess = adaptationLength != 0 && (packet[AdaptationFlagsOffset] & RandomAccessFlag) != 0;
        }

        if ((control & PayloadFlag) == 0)
        {
            payloadOffset = MpegTsPackets.PacketSize;
        }

        header = new(packetIdentifier, (packet[1] & PayloadStartFlag) != 0, payloadOffset, randomAccess);
        return true;
    }
}
