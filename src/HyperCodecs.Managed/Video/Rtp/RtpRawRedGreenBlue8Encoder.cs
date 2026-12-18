// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Video.Rtp;

/// <summary>Writes RFC 4175 RTP packets for progressive, uncompressed RGB8 video.</summary>
public static class RtpRawRedGreenBlue8Encoder
{
    /// <summary>The size of one RGB8 pixel group under RFC 4175 §4.3.</summary>
    private const int PixelBytes = 3;

    /// <summary>The fixed RTP header size, with no contributing sources or extensions.</summary>
    private const int RtpHeaderBytes = 12;

    /// <summary>The RTP header plus the RFC 4175 extended sequence word.</summary>
    private const int FixedPacketBytes = RtpHeaderBytes + sizeof(ushort);

    /// <summary>The length, line number and pixel offset words for each scan-line fragment.</summary>
    private const int SegmentHeaderBytes = SegmentColumnOffset + sizeof(ushort);

    /// <summary>The smallest scan-line segment used by this encoder.</summary>
    private const int MinimumSegmentBytes = SegmentHeaderBytes + PixelBytes;

    /// <summary>The minimum RTP packet size, with one pixel group.</summary>
    private const int MinimumPacketBytes = FixedPacketBytes + MinimumSegmentBytes;

    /// <summary>The largest UDP payload that fits in an IPv4 datagram with no IP options.</summary>
    private const int MaximumPacketBytes = 65_507;

    /// <summary>The first dynamic RTP payload type.</summary>
    private const byte MinimumPayloadType = 96;

    /// <summary>The largest seven-bit RTP payload type.</summary>
    private const byte MaximumPayloadType = 127;

    /// <summary>The RTP version is 2, with no padding, extensions, or contributing sources.</summary>
    private const byte RtpVersionFlags = 0x80;

    /// <summary>The end-of-frame bit in the RTP payload type byte.</summary>
    private const byte MarkerBit = 0x80;

    /// <summary>The most significant bit of a scan-line offset, set when another line header follows.</summary>
    private const ushort ContinuationBit = 0x8000;

    /// <summary>The offset of the low sequence-number word.</summary>
    private const int SequenceOffset = 2;

    /// <summary>The offset of the RTP timestamp.</summary>
    private const int TimestampOffset = 4;

    /// <summary>The offset of the synchronization source identifier.</summary>
    private const int SynchronizationSourceOffset = 8;

    /// <summary>The number of bits in each serialized sequence word.</summary>
    private const int SequenceWordBits = 16;

    /// <summary>The offset of the line number in a scan-line header.</summary>
    private const int SegmentLineOffset = sizeof(ushort);

    /// <summary>The offset of the continuation flag and column number in a scan-line header.</summary>
    private const int SegmentColumnOffset = sizeof(ushort) + sizeof(ushort);

    /// <summary>Writes one RTP packet, filling it with as many whole pixel groups as fit.</summary>
    /// <param name="pixels">The full frame, packed red, green, then blue, with no row padding.</param>
    /// <param name="frame">Frame dimensions and the timestamp shared by all its packets.</param>
    /// <param name="header">The session and sequence values for this packet.</param>
    /// <param name="pixelOffset">The first pixel to transmit, starting at zero for the first packet.</param>
    /// <param name="destination">The writable packet span, sized to the path MTU minus IP and UDP overhead. It must not overwrite source pixels needed by later calls.</param>
    /// <param name="cancellationToken">Cancels before any bytes are written.</param>
    /// <returns>The packet length and the next pixel offset.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions, pixel count, source offset, payload type, or packet capacity is outside its supported range.</exception>
    public static RtpRawPacketResult EncodePacket(
        ReadOnlySpan<byte> pixels,
        RtpRawRedGreenBlue8Frame frame,
        RtpRawPacketHeader header,
        int pixelOffset,
        Span<byte> destination,
        CancellationToken cancellationToken)
    {
        var pixelCount = ValidateFrame(pixels, frame);
        ArgumentOutOfRangeException.ThrowIfNegative(pixelOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pixelOffset, pixelCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(header.PayloadType, MinimumPayloadType, nameof(header));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(header.PayloadType, MaximumPayloadType, nameof(header));
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, MinimumPacketBytes, nameof(destination));
        cancellationToken.ThrowIfCancellationRequested();

        var firstLine = Math.DivRem(pixelOffset, frame.Width, out var firstColumn);
        var layout = MeasurePacket(frame.Width, firstColumn, pixelCount - pixelOffset, Math.Min(destination.Length, MaximumPacketBytes));
        var nextPixelOffset = pixelOffset + layout.PixelCount;
        var isLastPacket = nextPixelOffset == pixelCount;
        var payloadStart = FixedPacketBytes + (layout.SegmentCount * SegmentHeaderBytes);
        var payloadBytes = layout.PixelCount * PixelBytes;

        // All fragments are consecutive pieces of the tightly packed frame.
        pixels.Slice(pixelOffset * PixelBytes, payloadBytes).CopyTo(destination[payloadStart..]);
        WriteRtpHeader(destination, frame.Timestamp, header, isLastPacket);
        WriteScanLineHeaders(destination[FixedPacketBytes..payloadStart], frame.Width, firstLine, firstColumn, layout.PixelCount);
        return new(payloadStart + payloadBytes, nextPixelOffset, isLastPacket);
    }

    /// <summary>Checks the dimensions from RFC 4175 §6.1 and the exact packed buffer length.</summary>
    /// <param name="pixels">The packed source bytes.</param>
    /// <param name="frame">The advertised frame geometry.</param>
    /// <returns>The number of available pixels.</returns>
    private static int ValidateFrame(ReadOnlySpan<byte> pixels, RtpRawRedGreenBlue8Frame frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Width, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Height, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Width, short.MaxValue, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Height, short.MaxValue, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual((long)pixels.Length, (long)frame.Width * frame.Height * PixelBytes, nameof(pixels));
        return pixels.Length / PixelBytes;
    }

    /// <summary>Finds the maximal prefix of the remaining pixels that fits in the packet.</summary>
    /// <param name="width">The number of pixels in a scan line.</param>
    /// <param name="firstColumn">The column at which the packet starts.</param>
    /// <param name="remainingPixels">The number of pixels left to transmit.</param>
    /// <param name="capacity">The packet capacity, including the fixed header.</param>
    /// <returns>The pixel and scan-line fragment counts.</returns>
    private static RtpRawPacketLayout MeasurePacket(int width, int firstColumn, int remainingPixels, int capacity)
    {
        var availableBytes = capacity - FixedPacketBytes;
        var payloadPixels = 0;
        var segments = 0;
        var column = firstColumn;
        while (payloadPixels < remainingPixels && availableBytes >= MinimumSegmentBytes)
        {
            var fragmentPixels = Math.Min(width - column, (availableBytes - SegmentHeaderBytes) / PixelBytes);
            availableBytes -= SegmentHeaderBytes + (fragmentPixels * PixelBytes);
            payloadPixels += fragmentPixels;
            segments++;
            column = 0;
        }

        return new(payloadPixels, segments);
    }

    /// <summary>Writes the RTP header and the extended sequence word from RFC 4175 §§4.1 and 4.2.</summary>
    /// <param name="destination">The complete packet destination.</param>
    /// <param name="timestamp">The frame sampling time.</param>
    /// <param name="header">The session and sequence values for this packet.</param>
    /// <param name="isLastPacket">Whether to set the RTP marker.</param>
    private static void WriteRtpHeader(Span<byte> destination, uint timestamp, RtpRawPacketHeader header, bool isLastPacket)
    {
        destination[0] = RtpVersionFlags;
        destination[1] = (byte)(header.PayloadType | (isLastPacket ? MarkerBit : 0));
        BinaryPrimitives.WriteUInt16BigEndian(destination[SequenceOffset..], unchecked((ushort)header.SequenceNumber));
        BinaryPrimitives.WriteUInt32BigEndian(destination[TimestampOffset..], timestamp);
        BinaryPrimitives.WriteUInt32BigEndian(destination[SynchronizationSourceOffset..], header.SynchronizationSource);
        BinaryPrimitives.WriteUInt16BigEndian(destination[RtpHeaderBytes..], (ushort)(header.SequenceNumber >> SequenceWordBits));
    }

    /// <summary>Writes progressive scan-line headers in the order specified by RFC 4175 §4.2.</summary>
    /// <param name="headers">The space reserved for the scan-line headers.</param>
    /// <param name="width">The number of pixels in a scan line.</param>
    /// <param name="firstLine">The first scan line represented by this packet.</param>
    /// <param name="firstColumn">The column at which the packet starts.</param>
    /// <param name="pixelCount">The number of pixels in the payload.</param>
    private static void WriteScanLineHeaders(Span<byte> headers, int width, int firstLine, int firstColumn, int pixelCount)
    {
        var line = firstLine;
        var column = firstColumn;
        var remainingPixels = pixelCount;
        while (!headers.IsEmpty)
        {
            var segmentPixels = Math.Min(width - column, remainingPixels);
            var continuation = headers.Length > SegmentHeaderBytes ? ContinuationBit : 0;
            BinaryPrimitives.WriteUInt16BigEndian(headers, (ushort)(segmentPixels * PixelBytes));
            BinaryPrimitives.WriteUInt16BigEndian(headers[SegmentLineOffset..], (ushort)line);
            BinaryPrimitives.WriteUInt16BigEndian(headers[SegmentColumnOffset..], (ushort)(column | continuation));
            remainingPixels -= segmentPixels;
            headers = headers[SegmentHeaderBytes..];
            line++;
            column = 0;
        }
    }

    /// <summary>The layout of a packet before its headers and data are written.</summary>
    /// <param name="PixelCount">The number of consecutive pixels to write.</param>
    /// <param name="SegmentCount">The number of scan-line headers to write.</param>
    private readonly record struct RtpRawPacketLayout(int PixelCount, int SegmentCount);
}
