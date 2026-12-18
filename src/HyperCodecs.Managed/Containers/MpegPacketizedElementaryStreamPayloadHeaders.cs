// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Containers;

/// <summary>Reads packet headers under ISO/IEC 11172-1 §2.4.3.3 and H.222.0 §2.4.3.6.</summary>
internal static class MpegPacketizedElementaryStreamPayloadHeaders
{
    /// <summary>The size of the fixed start code, stream identifier, and length.</summary>
    internal const int PacketPrefixLength = 6;

    /// <summary>The maximum body bytes that can belong to a packet header.</summary>
    internal const int MaximumHeaderLength = FixedMpeg2HeaderLength + byte.MaxValue;

    /// <summary>The presentation clock advances at 90 kHz before wrapping.</summary>
    internal const int ClockFrequency = 90_000;

    /// <summary>The period of the 33-bit encoded timestamp.</summary>
    internal const long ClockPeriod = 1L << ClockBits;

    /// <summary>The width of a timestamp before it wraps.</summary>
    private const int ClockBits = 33;

    /// <summary>The fixed MPEG-2 flag and optional data length fields.</summary>
    private const int FixedMpeg2HeaderLength = 3;

    /// <summary>Masks the two possible forms of the MPEG-2 header signature.</summary>
    private const byte HeaderKindMask = 0xC0;

    /// <summary>Identifies an MPEG-2 packet body.</summary>
    private const byte Mpeg2HeaderKind = 0x80;

    /// <summary>Masks the MPEG-2 packet scrambling flags.</summary>
    private const byte ScramblingMask = 0x30;

    /// <summary>Marks an optional MPEG-1 decoder buffer descriptor.</summary>
    private const byte BufferDescriptorKind = 0x40;

    /// <summary>The size of the optional MPEG-1 decoder buffer descriptor.</summary>
    private const int BufferDescriptorLength = 2;

    /// <summary>The largest number of stuffing bytes allowed in an MPEG-1 packet header.</summary>
    private const int MaximumMpeg1Stuffing = 16;

    /// <summary>The MPEG-1 marker present when neither timestamp is stored.</summary>
    private const byte NoMpeg1Timestamp = 0x0F;

    /// <summary>The MPEG-2 flags selecting a presentation timestamp only.</summary>
    private const byte PresentationOnly = 0x80;

    /// <summary>The MPEG-2 flags selecting both clock timestamps.</summary>
    private const byte BothTimestamps = 0xC0;

    /// <summary>The high nibble of a presentation timestamp that occurs alone.</summary>
    private const byte PresentationOnlyPrefix = 0x20;

    /// <summary>The high nibble of a presentation timestamp preceding a decoding timestamp.</summary>
    private const byte PresentationThenDecodingPrefix = 0x30;

    /// <summary>The high nibble of a decoding timestamp.</summary>
    private const byte DecodingTimestampPrefix = 0x10;

    /// <summary>The mask for the four-bit timestamp field identifier.</summary>
    private const byte TimestampPrefixMask = 0xF0;

    /// <summary>The length of a marker-delimited 33-bit timestamp.</summary>
    private const int TimestampLength = 5;

    /// <summary>The offset of the second 15-bit timestamp word and its marker.</summary>
    private const int LowerClockWordOffset = 3;

    /// <summary>The mask for the upper three clock bits in the first byte.</summary>
    private const byte UpperClockMask = 0x0E;

    /// <summary>The number of clock bits following the upper three bits.</summary>
    private const int UpperClockShift = 29;

    /// <summary>The number of clock bits following the middle word.</summary>
    private const int MiddleClockShift = 15;

    /// <summary>Reads the header including any presentation and decoding timestamps.</summary>
    /// <param name="body">At most the first <see cref="MaximumHeaderLength"/> bytes after the packet length.</param>
    /// <param name="header">The payload position and optional presentation timestamp.</param>
    /// <returns>Whether an unencrypted, structurally valid header was available.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> body, out MpegPacketizedElementaryStreamPayloadHeader header)
    {
        header = default;
        if (body.IsEmpty)
        {
            return false;
        }

        return (body[0] & HeaderKindMask) == Mpeg2HeaderKind ? TryReadMpeg2(body, out header) : TryReadMpeg1(body, out header);
    }

    /// <summary>Reads flags and the explicit MPEG-2 header data length.</summary>
    /// <param name="body">The available bytes after the packet length.</param>
    /// <param name="header">The payload position and optional presentation timestamp.</param>
    /// <returns>Whether the fixed header and the selected timestamps are valid.</returns>
    private static bool TryReadMpeg2(ReadOnlySpan<byte> body, out MpegPacketizedElementaryStreamPayloadHeader header)
    {
        header = default;
        if (body.Length < FixedMpeg2HeaderLength || (body[0] & ScramblingMask) != 0)
        {
            return false;
        }

        var optionalLength = body[FixedMpeg2HeaderLength - 1];
        var payloadOffset = FixedMpeg2HeaderLength + optionalLength;
        if (body.Length < payloadOffset)
        {
            return false;
        }

        var optional = body.Slice(FixedMpeg2HeaderLength, optionalLength);
        var flags = body[1] & HeaderKindMask;
        if (!TryReadClock(optional, flags, out var timestamp))
        {
            return false;
        }

        header = new(payloadOffset, timestamp);
        return true;
    }

    /// <summary>Reads the MPEG-1 stuffing, buffer descriptor and timestamps.</summary>
    /// <param name="body">The available bytes after the packet length.</param>
    /// <param name="header">The payload position and optional presentation timestamp.</param>
    /// <returns>Whether the selected MPEG-1 fields are available and valid.</returns>
    private static bool TryReadMpeg1(ReadOnlySpan<byte> body, out MpegPacketizedElementaryStreamPayloadHeader header)
    {
        header = default;
        var offset = body[..Math.Min(body.Length, MaximumMpeg1Stuffing + 1)].IndexOfAnyExcept(byte.MaxValue);
        if (offset < 0)
        {
            return false;
        }

        if ((body[offset] & HeaderKindMask) == BufferDescriptorKind)
        {
            offset += BufferDescriptorLength;
        }

        if (offset >= body.Length)
        {
            return false;
        }

        return TryReadMpeg1Clock(body[offset..], offset, out header);
    }

    /// <summary>Reads the MPEG-1 timestamp fields at the end of a packet header.</summary>
    /// <param name="clockData">The bytes beginning at the timestamp indicator.</param>
    /// <param name="offset">The indicator's offset after the packet length.</param>
    /// <param name="header">The payload position and optional presentation timestamp.</param>
    /// <returns>Whether the indicator and clock fields are valid.</returns>
    private static bool TryReadMpeg1Clock(ReadOnlySpan<byte> clockData, int offset, out MpegPacketizedElementaryStreamPayloadHeader header)
    {
        if (clockData[0] == NoMpeg1Timestamp)
        {
            header = new(offset + 1, null);
            return true;
        }

        var prefix = clockData[0] & TimestampPrefixMask;
        var hasDecodingTimestamp = prefix == PresentationThenDecodingPrefix;
        var flags = hasDecodingTimestamp ? BothTimestamps : PresentationOnly;
        if (!TryReadClock(clockData, flags, out var timestamp))
        {
            header = default;
            return false;
        }

        header = new(offset + TimestampLength + (hasDecodingTimestamp ? TimestampLength : 0), timestamp);
        return true;
    }

    /// <summary>Validates the chosen clock fields and recovers the presentation time.</summary>
    /// <param name="data">The bytes containing any clock fields.</param>
    /// <param name="flags">The packet's two timestamp presence flags.</param>
    /// <param name="presentationTimestamp">The recovered presentation time in 90 kHz ticks.</param>
    /// <returns>Whether the clock flags and fields are consistent.</returns>
    private static bool TryReadClock(ReadOnlySpan<byte> data, int flags, out long? presentationTimestamp)
    {
        presentationTimestamp = null;
        if (flags == 0)
        {
            return true;
        }

        var prefix = flags switch
        {
            PresentationOnly => PresentationOnlyPrefix,
            BothTimestamps => PresentationThenDecodingPrefix,
            _ => 0,
        };

        if (prefix == 0 || !TryReadTimestamp(data, prefix, out var ticks))
        {
            return false;
        }

        presentationTimestamp = ticks;
        return flags != BothTimestamps || TryReadTimestamp(data[TimestampLength..], DecodingTimestampPrefix, out _);
    }

    /// <summary>Reads the three marked parts of a 33-bit MPEG clock.</summary>
    /// <param name="data">The bytes beginning at the clock field.</param>
    /// <param name="prefix">The expected identifier in the first four bits.</param>
    /// <param name="ticks">The reconstructed clock value, modulo 2³³.</param>
    /// <returns>Whether the field and all three markers were present.</returns>
    private static bool TryReadTimestamp(ReadOnlySpan<byte> data, int prefix, out long ticks)
    {
        ticks = 0;
        if (data.Length < TimestampLength || (data[0] & TimestampPrefixMask) != prefix)
        {
            return false;
        }

        var middle = BinaryPrimitives.ReadUInt16BigEndian(data[1..]);
        var lower = BinaryPrimitives.ReadUInt16BigEndian(data[LowerClockWordOffset..]);
        if ((data[0] & middle & lower & 1) == 0)
        {
            return false;
        }

        ticks = ((long)(data[0] & UpperClockMask) << UpperClockShift) | ((long)(middle >> 1) << MiddleClockShift) | (uint)(lower >> 1);
        return true;
    }
}
