// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Writes the MPEG-2 packetized elementary stream header defined in H.222.0 §2.4.3.6.</summary>
internal static class MpegTsPacketizedElementaryStream
{
    /// <summary>The packetized elementary stream prefix, stream identifier and packet length field.</summary>
    private const int PrefixSize = 6;

    /// <summary>The flags and packetized elementary stream header-data length byte following the prefix.</summary>
    private const int HeaderFieldsSize = 3;

    /// <summary>The number of wire bytes occupied by a 33-bit timestamp and its markers.</summary>
    private const int TimestampSize = 5;

    /// <summary>The first offset at which an optional timestamp is stored.</summary>
    private const int TimestampOffset = PrefixSize + HeaderFieldsSize;

    /// <summary>The offset of the big-endian packetized elementary stream packet length field.</summary>
    private const int PacketLengthOffset = 4;

    /// <summary>The offset of the packetized elementary stream extension flags.</summary>
    private const int ExtensionFlagsOffset = PrefixSize + 1;

    /// <summary>The offset of the packetized elementary stream optional data length.</summary>
    private const int OptionalLengthOffset = TimestampOffset - 1;

    /// <summary>The fixed '10' bits and the access-unit alignment indicator.</summary>
    private const byte AlignedPacketizedElementaryStream = 0x84;

    /// <summary>The packetized elementary stream flags indicating that only a presentation timestamp is encoded.</summary>
    private const byte WithPresentationTimestamp = 0x80;

    /// <summary>The packetized elementary stream flags indicating that both a presentation timestamp and decoding timestamp are encoded.</summary>
    private const byte WithPresentationTimestampAndDecodingTimestamp = 0xC0;

    /// <summary>The prefix of a presentation timestamp field when there is no decoding timestamp.</summary>
    private const byte PresentationTimestampOnlyPrefix = 0x20;

    /// <summary>The prefix of a presentation timestamp field when decoding timestamp follows.</summary>
    private const byte PresentationTimestampAndDecodingTimestampPrefix = 0x30;

    /// <summary>The prefix of a decoding timestamp field.</summary>
    private const byte DecodingTimestampPrefix = 0x10;

    /// <summary>The shift of the first, three-bit portion of a timestamp.</summary>
    private const int UpperTimestampShift = 30;

    /// <summary>The shift of the middle, 15-bit portion of a timestamp.</summary>
    private const int MiddleTimestampShift = 15;

    /// <summary>The mask isolating the three high bits of the 33-bit timestamp.</summary>
    private const int UpperTimestampMask = 0x07;

    /// <summary>The mask for one of the two 15-bit portions of a timestamp.</summary>
    private const int TimestampWordMask = 0x7FFF;

    /// <summary>Returns the size of the header for the given timestamps.</summary>
    /// <param name="timing">Presentation and decoding clock readings.</param>
    /// <returns>The size of the packetized elementary stream header in bytes.</returns>
    internal static int HeaderSize(MpegTsH264Timing timing) =>
        TimestampOffset + (timing.DecodingTimestamp == timing.PresentationTimestamp ? TimestampSize : TimestampSize + TimestampSize);

    /// <summary>Writes a video packetized elementary stream header with one or two timestamps.</summary>
    /// <param name="destination">The destination starting at the packetized elementary stream start code.</param>
    /// <param name="accessUnitLength">The full access-unit byte count.</param>
    /// <param name="timing">Presentation and decoding clock readings.</param>
    internal static void WriteHeader(Span<byte> destination, int accessUnitLength, MpegTsH264Timing timing)
    {
        // H.222.0 §2.14.1: carry Annex B H.264 as video packetized elementary stream 0.
        ReadOnlySpan<byte> prefix = [0x00, 0x00, 0x01, 0xE0];
        prefix.CopyTo(destination);
        var hasDecodingTimestamp = timing.DecodingTimestamp != timing.PresentationTimestamp;
        var optionalSize = hasDecodingTimestamp ? TimestampSize + TimestampSize : TimestampSize;
        var overhead = HeaderFieldsSize + optionalSize;
        var packetLength = accessUnitLength <= ushort.MaxValue - overhead ? accessUnitLength + overhead : 0;
        BinaryPrimitives.WriteUInt16BigEndian(destination[PacketLengthOffset..], (ushort)packetLength);
        destination[PrefixSize] = AlignedPacketizedElementaryStream;
        destination[ExtensionFlagsOffset] = hasDecodingTimestamp ? WithPresentationTimestampAndDecodingTimestamp : WithPresentationTimestamp;
        destination[OptionalLengthOffset] = (byte)optionalSize;
        WriteTimestamp(destination[TimestampOffset..], timing.PresentationTimestamp, hasDecodingTimestamp ? PresentationTimestampAndDecodingTimestampPrefix : PresentationTimestampOnlyPrefix);
        if (hasDecodingTimestamp)
        {
            WriteTimestamp(destination[(TimestampOffset + TimestampSize)..], timing.DecodingTimestamp, DecodingTimestampPrefix);
        }
    }

    /// <summary>Writes one timestamp modulo 2³³, including the three marker bits.</summary>
    /// <param name="destination">The five-byte timestamp field.</param>
    /// <param name="value">The absolute 90 kHz timestamp.</param>
    /// <param name="prefix">The high nibble distinguishing presentation timestamp or decoding timestamp.</param>
    private static void WriteTimestamp(Span<byte> destination, long value, byte prefix)
    {
        destination[0] = (byte)(prefix | (((value >> UpperTimestampShift) & UpperTimestampMask) << 1) | 1);
        BinaryPrimitives.WriteUInt16BigEndian(destination[1..], (ushort)((((value >> MiddleTimestampShift) & TimestampWordMask) << 1) | 1));
        BinaryPrimitives.WriteUInt16BigEndian(destination[(1 + sizeof(ushort))..], (ushort)(((value & TimestampWordMask) << 1) | 1));
    }
}
