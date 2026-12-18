// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>What the start of a data packet says: its layout and where its payloads lie.</summary>
/// <param name="HeaderLength">The bytes of the packet before its payloads.</param>
/// <param name="PacketLength">The bytes in the packet, padding included.</param>
/// <param name="PayloadEnd">The offset in the packet where payloads end and padding starts.</param>
/// <param name="HasMultiplePayloads">Whether the packet holds a payload count and several length-prefixed payloads rather than one.</param>
/// <param name="PropertyFlags">The flags that give the length types of the payload fields.</param>
/// <param name="SendTimeMilliseconds">The time the packet is sent, which a payload with no timing of its own takes as its presentation time.</param>
internal readonly record struct AsfPacketHeader(int HeaderLength, int PacketLength, int PayloadEnd, bool HasMultiplePayloads, int PropertyFlags, uint SendTimeMilliseconds)
{
    /// <summary>The bit of the first byte that says error correction data follows.</summary>
    private const int ErrorCorrectionPresent = 0x80;

    /// <summary>The bits of the first byte that give the bytes of error correction data.</summary>
    private const int ErrorCorrectionLengthMask = 0x0F;

    /// <summary>The bit of the length type flags that says the packet has several payloads.</summary>
    private const int MultiplePayloadsFlag = 1;

    /// <summary>The bits the sequence length type is shifted down by.</summary>
    private const int SequenceShift = 1;

    /// <summary>The bits the padding length type is shifted down by.</summary>
    private const int PaddingShift = 3;

    /// <summary>The bits the packet length type is shifted down by.</summary>
    private const int PacketLengthShift = 5;

    /// <summary>The mask of a length type.</summary>
    private const int LengthTypeMask = 3;

    /// <summary>The length type that codes a field in four bytes.</summary>
    private const int DoubleWordType = 3;

    /// <summary>Reads a packet's header.</summary>
    /// <param name="packet">The packet's bytes, at least as many as it holds.</param>
    /// <param name="packetSize">The size of a packet that does not give its own length.</param>
    /// <returns>The header.</returns>
    /// <exception cref="InvalidDataException">The header is cut short, or the packet's length or padding does not fit.</exception>
    internal static AsfPacketHeader Read(ReadOnlySpan<byte> packet, int packetSize)
    {
        var cursor = new AsfByteCursor(packet, 0);
        int flags = cursor.ReadByte();

        // When error correction data is present, the length type flags follow it and the first byte's own bit is not used.
        if ((flags & ErrorCorrectionPresent) != 0)
        {
            _ = cursor.Take(flags & ErrorCorrectionLengthMask);
            flags = cursor.ReadByte();
        }

        var propertyFlags = cursor.ReadByte();
        var length = cursor.ReadValue((flags >> PacketLengthShift) & LengthTypeMask);
        _ = cursor.ReadValue((flags >> SequenceShift) & LengthTypeMask);
        var padding = cursor.ReadValue((flags >> PaddingShift) & LengthTypeMask);
        var sendTime = cursor.ReadValue(DoubleWordType);
        _ = cursor.Take(sizeof(ushort));
        var packetLength = length == 0 ? packetSize : (int)Math.Min(length, int.MaxValue);
        if (packetLength > packet.Length || padding > packetLength - cursor.Position)
        {
            throw new InvalidDataException("An ASF data packet is longer than its data or its padding does not fit.");
        }

        return new(cursor.Position, packetLength, packetLength - (int)padding, (flags & MultiplePayloadsFlag) != 0, propertyFlags, sendTime);
    }
}
