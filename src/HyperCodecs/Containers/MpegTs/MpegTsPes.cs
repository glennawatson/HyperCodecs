// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Writes the MPEG-2 PES header defined in H.222.0 §2.4.3.6.</summary>
internal static class MpegTsPes
{
    /// <summary>The PES prefix, stream identifier and packet length field.</summary>
    private const int PrefixSize = 6;

    /// <summary>The flags and PES header-data length byte following the prefix.</summary>
    private const int HeaderFieldsSize = 3;

    /// <summary>The number of wire bytes occupied by a 33-bit timestamp and its markers.</summary>
    private const int TimestampSize = 5;

    /// <summary>The first offset at which an optional timestamp is stored.</summary>
    private const int TimestampOffset = PrefixSize + HeaderFieldsSize;

    /// <summary>The offset of the big-endian PES packet length field.</summary>
    private const int PacketLengthOffset = 4;

    /// <summary>The offset of the PES extension flags.</summary>
    private const int ExtensionFlagsOffset = PrefixSize + 1;

    /// <summary>The offset of the PES optional data length.</summary>
    private const int OptionalLengthOffset = TimestampOffset - 1;

    /// <summary>The fixed '10' bits and the access-unit alignment indicator.</summary>
    private const byte AlignedPes = 0x84;

    /// <summary>The PES flags indicating that only a PTS is encoded.</summary>
    private const byte WithPts = 0x80;

    /// <summary>The PES flags indicating that both a PTS and DTS are encoded.</summary>
    private const byte WithPtsAndDts = 0xC0;

    /// <summary>The prefix of a PTS field when there is no DTS.</summary>
    private const byte PtsOnlyPrefix = 0x20;

    /// <summary>The prefix of a PTS field when DTS follows.</summary>
    private const byte PtsAndDtsPrefix = 0x30;

    /// <summary>The prefix of a DTS field.</summary>
    private const byte DtsPrefix = 0x10;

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
    /// <returns>The size of the PES header in bytes.</returns>
    internal static int HeaderSize(MpegTsAvcTiming timing) =>
        TimestampOffset + (timing.DecodingTimestamp == timing.PresentationTimestamp ? TimestampSize : TimestampSize + TimestampSize);

    /// <summary>Writes a video PES header with one or two timestamps.</summary>
    /// <param name="destination">The destination starting at the PES start code.</param>
    /// <param name="accessUnitLength">The full access-unit byte count.</param>
    /// <param name="timing">Presentation and decoding clock readings.</param>
    internal static void WriteHeader(Span<byte> destination, int accessUnitLength, MpegTsAvcTiming timing)
    {
        // H.222.0 §2.14.1: carry Annex B AVC as video PES stream 0.
        ReadOnlySpan<byte> prefix = [0x00, 0x00, 0x01, 0xE0];
        prefix.CopyTo(destination);
        var hasDts = timing.DecodingTimestamp != timing.PresentationTimestamp;
        var optionalSize = hasDts ? TimestampSize + TimestampSize : TimestampSize;
        var overhead = HeaderFieldsSize + optionalSize;
        var packetLength = accessUnitLength <= ushort.MaxValue - overhead ? accessUnitLength + overhead : 0;
        BinaryPrimitives.WriteUInt16BigEndian(destination[PacketLengthOffset..], (ushort)packetLength);
        destination[PrefixSize] = AlignedPes;
        destination[ExtensionFlagsOffset] = hasDts ? WithPtsAndDts : WithPts;
        destination[OptionalLengthOffset] = (byte)optionalSize;
        WriteTimestamp(destination[TimestampOffset..], timing.PresentationTimestamp, hasDts ? PtsAndDtsPrefix : PtsOnlyPrefix);
        if (hasDts)
        {
            WriteTimestamp(destination[(TimestampOffset + TimestampSize)..], timing.DecodingTimestamp, DtsPrefix);
        }
    }

    /// <summary>Writes one timestamp modulo 2³³, including the three marker bits.</summary>
    /// <param name="destination">The five-byte timestamp field.</param>
    /// <param name="value">The absolute 90 kHz timestamp.</param>
    /// <param name="prefix">The high nibble distinguishing PTS or DTS.</param>
    private static void WriteTimestamp(Span<byte> destination, long value, byte prefix)
    {
        destination[0] = (byte)(prefix | (((value >> UpperTimestampShift) & UpperTimestampMask) << 1) | 1);
        BinaryPrimitives.WriteUInt16BigEndian(destination[1..], (ushort)((((value >> MiddleTimestampShift) & TimestampWordMask) << 1) | 1));
        BinaryPrimitives.WriteUInt16BigEndian(destination[(1 + sizeof(ushort))..], (ushort)(((value & TimestampWordMask) << 1) | 1));
    }
}
