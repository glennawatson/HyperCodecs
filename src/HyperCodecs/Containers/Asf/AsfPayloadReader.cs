// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads the payloads of a data packet: single, multiple and compressed.</summary>
internal static class AsfPayloadReader
{
    /// <summary>The bit of a payload's first byte that marks a key frame.</summary>
    private const int KeyFrameBit = 0x80;

    /// <summary>The mask of the payload count in the payload flags of a packet with several payloads.</summary>
    private const int CountMask = 0x3F;

    /// <summary>The bits the payload length type is shifted down by in the payload flags.</summary>
    private const int PayloadLengthShift = 6;

    /// <summary>The mask of a length type.</summary>
    private const int LengthTypeMask = 3;

    /// <summary>The bits the media object number length type is shifted down by in the property flags.</summary>
    private const int ObjectNumberShift = 4;

    /// <summary>The bits the offset length type is shifted down by in the property flags.</summary>
    private const int OffsetShift = 2;

    /// <summary>The replicated data length that marks a compressed payload.</summary>
    private const int CompressedLength = 1;

    /// <summary>The fewest bytes of replicated data that hold the media object's size and presentation time.</summary>
    private const int TimedLength = 8;

    /// <summary>Reads the payloads of a packet and adds their media objects.</summary>
    /// <param name="packet">The packet's bytes.</param>
    /// <param name="header">The packet's header.</param>
    /// <param name="packetOffset">The file offset of the packet.</param>
    /// <param name="state">Receives the media objects.</param>
    /// <exception cref="InvalidDataException">A payload does not fit in the packet. Payloads before it are already added.</exception>
    internal static void Read(ReadOnlySpan<byte> packet, in AsfPacketHeader header, long packetOffset, ref AsfScanState state)
    {
        var cursor = new AsfByteCursor(packet[..header.PayloadEnd], header.HeaderLength);
        var count = 1;
        var lengthType = 0;
        if (header.HasMultiplePayloads)
        {
            int flags = cursor.ReadByte();
            count = flags & CountMask;
            lengthType = flags >> PayloadLengthShift;
        }

        for (var index = 0; index < count; index++)
        {
            ReadPayload(ref cursor, header, lengthType, packetOffset, ref state);
        }
    }

    /// <summary>Reads one payload.</summary>
    /// <param name="cursor">The packet, positioned at the payload.</param>
    /// <param name="header">The packet's header.</param>
    /// <param name="lengthType">The length type of the payload length field of a packet with several payloads.</param>
    /// <param name="packetOffset">The file offset of the packet.</param>
    /// <param name="state">Receives the media objects.</param>
    private static void ReadPayload(ref AsfByteCursor cursor, in AsfPacketHeader header, int lengthType, long packetOffset, ref AsfScanState state)
    {
        var stream = cursor.ReadByte();
        var objectNumber = cursor.ReadValue((header.PropertyFlags >> ObjectNumberShift) & LengthTypeMask);
        var offset = cursor.ReadValue((header.PropertyFlags >> OffsetShift) & LengthTypeMask);
        var replicated = cursor.Take(ToLength(cursor.ReadValue(header.PropertyFlags & LengthTypeMask)));
        var length = header.HasMultiplePayloads ? ToLength(cursor.ReadValue(lengthType)) : cursor.Remaining;
        var fileOffset = packetOffset + cursor.Position;
        var data = cursor.Take(length);
        var payload = new AsfPayload(stream & AsfStream.NumberMask, (stream & KeyFrameBit) != 0, objectNumber, offset, 0, 0, fileOffset, length, packetOffset);
        switch (replicated.Length)
        {
            case 0:
            {
                state.AddWhole(payload with { TimeMilliseconds = header.SendTimeMilliseconds });
                break;
            }

            case CompressedLength:
            {
                AddCompressed(data, replicated[0], payload, ref state);
                break;
            }

            case >= TimedLength:
            {
                var size = BinaryPrimitives.ReadUInt32LittleEndian(replicated);
                state.AddFragment(payload with { ObjectSize = size, TimeMilliseconds = BinaryPrimitives.ReadUInt32LittleEndian(replicated[sizeof(uint)..]) });
                break;
            }

            default:
            {
                // The specification allows only 0, 1 and at least 8 bytes of replicated data, so the payload cannot be placed.
                break;
            }
        }
    }

    /// <summary>Adds the media objects of a compressed payload: sub-payloads that each hold a whole object, a fixed time apart.</summary>
    /// <param name="data">The payload's data: a length byte then data for each sub-payload.</param>
    /// <param name="delta">The milliseconds between the sub-payloads' presentation times.</param>
    /// <param name="payload">The payload, whose offset field holds the first presentation time.</param>
    /// <param name="state">Receives the media objects.</param>
    private static void AddCompressed(ReadOnlySpan<byte> data, byte delta, in AsfPayload payload, ref AsfScanState state)
    {
        var position = 0;
        for (var index = 0; position < data.Length; index++)
        {
            var length = (int)data[position];
            position++;
            if (length > data.Length - position)
            {
                return;
            }

            state.AddWhole(payload with { Length = length, FileOffset = payload.FileOffset + position, TimeMilliseconds = payload.Offset + (uint)(index * delta) });
            position += length;
        }
    }

    /// <summary>Limits a length read from a packet to what an int holds, so reading it fails instead of wrapping.</summary>
    /// <param name="value">The length.</param>
    /// <returns>The length, or the largest int.</returns>
    private static int ToLength(uint value) => (int)Math.Min(value, int.MaxValue);
}
