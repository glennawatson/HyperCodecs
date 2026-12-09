// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.Rtp;

namespace HyperCodecs.Tests;

/// <summary>Reads the wire structure used to validate RFC 4175 RGB8 packets.</summary>
internal static class RtpRawRedGreenBlue8PacketChecks
{
    /// <summary>The basic RTP header plus the high sequence number word.</summary>
    private const int FixedHeaderLength = 14;

    /// <summary>The length of each scan-line header.</summary>
    private const int ScanLineHeaderLength = 6;

    /// <summary>The offset of the 16-bit line number in the scan-line header.</summary>
    private const int LineOffset = 2;

    /// <summary>The offset of the 16-bit continuation flag and pixel index in the scan-line header.</summary>
    private const int ColumnOffset = 4;

    /// <summary>The mask for the continuation flag in the first column byte.</summary>
    private const byte HighBit = 0x80;

    /// <summary>The 15-bit pixel offset mask.</summary>
    private const ushort ColumnMask = 0x7FFF;

    /// <summary>The size in bytes of a packed RGB8 pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>Checks the RTP fields that stay independent of packet fragmentation.</summary>
    /// <param name="packet">The complete packet.</param>
    /// <param name="header">The expected session and sequence values.</param>
    /// <param name="timestamp">The expected RTP timestamp.</param>
    /// <param name="isLast">Whether this packet must have the marker bit.</param>
    /// <returns>Whether the encoded fields match.</returns>
    internal static bool MatchesHeader(ReadOnlySpan<byte> packet, RtpRawPacketHeader header, uint timestamp, bool isLast)
    {
        const int SequenceLowOffset = 2;
        const int SequenceHighOffset = 12;
        const int SequenceWordBits = 16;
        const int TimestampOffset = 4;
        const int SynchronizationSourceOffset = 8;
        var lowSequence = BinaryPrimitives.ReadUInt16BigEndian(packet[SequenceLowOffset..]);
        var highSequence = BinaryPrimitives.ReadUInt16BigEndian(packet[SequenceHighOffset..]);
        var sequence = ((uint)highSequence << SequenceWordBits) | lowSequence;
        var payloadByte = header.PayloadType | (isLast ? HighBit : 0);
        return packet[0] == HighBit && packet[1] == payloadByte && sequence == header.SequenceNumber
            && BinaryPrimitives.ReadUInt32BigEndian(packet[TimestampOffset..]) == timestamp
            && BinaryPrimitives.ReadUInt32BigEndian(packet[SynchronizationSourceOffset..]) == header.SynchronizationSource;
    }

    /// <summary>Compares the scan-line fragment bytes with the corresponding input pixels.</summary>
    /// <param name="packet">The complete packet.</param>
    /// <param name="width">The width of each scan line in pixels.</param>
    /// <param name="expectedPixel">The expected first source pixel.</param>
    /// <param name="pixels">The packed source raster.</param>
    /// <returns>The next expected source pixel, or minus one on a mismatch.</returns>
    internal static int ReadPixels(ReadOnlySpan<byte> packet, int width, int expectedPixel, ReadOnlySpan<byte> pixels)
    {
        var payloadStart = FindPayloadStart(packet);
        var headers = packet[FixedHeaderLength..payloadStart];
        var payload = packet[payloadStart..];
        var nextPixel = expectedPixel;
        while (!headers.IsEmpty)
        {
            var count = BinaryPrimitives.ReadUInt16BigEndian(headers);
            var line = BinaryPrimitives.ReadUInt16BigEndian(headers[LineOffset..]);
            var column = BinaryPrimitives.ReadUInt16BigEndian(headers[ColumnOffset..]) & ColumnMask;
            if (!MatchesFragment(payload, count, width - column, pixels[(nextPixel * PixelBytes)..])
                || (line * width) + column != nextPixel)
            {
                return -1;
            }

            nextPixel += count / PixelBytes;
            headers = headers[ScanLineHeaderLength..];
            payload = payload[count..];
        }

        return payload.IsEmpty ? nextPixel : -1;
    }

    /// <summary>Locates the first sample after the last scan-line header.</summary>
    /// <param name="packet">The complete packet.</param>
    /// <returns>The payload offset in bytes.</returns>
    private static int FindPayloadStart(ReadOnlySpan<byte> packet)
    {
        var offset = FixedHeaderLength;
        while ((packet[offset + ColumnOffset] & HighBit) != 0)
        {
            offset += ScanLineHeaderLength;
        }

        return offset + ScanLineHeaderLength;
    }

    /// <summary>Checks one whole-group fragment against both bounds and the source samples.</summary>
    /// <param name="payload">The remaining payload bytes.</param>
    /// <param name="count">The fragment length declared in the packet.</param>
    /// <param name="linePixels">The number of pixels remaining in this scan line.</param>
    /// <param name="pixels">The remaining source pixels.</param>
    /// <returns>Whether this fragment has the correct length and samples.</returns>
    private static bool MatchesFragment(ReadOnlySpan<byte> payload, int count, int linePixels, ReadOnlySpan<byte> pixels) =>
        count > 0 && count % PixelBytes == 0 && count <= linePixels * PixelBytes
        && count <= payload.Length && count <= pixels.Length && payload[..count].SequenceEqual(pixels[..count]);
}
