// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Reads the pack header defined by ISO/IEC 11172-1 §2.4.3.2 and H.222.0 §2.5.3.3.</summary>
internal static class MpegProgramPackHeader
{
    /// <summary>The program-stream pack start code.</summary>
    internal const uint StartCode = 0x000001BA;

    /// <summary>The length of a MPEG-2 pack header including the maximum stuffing.</summary>
    internal const int MaximumLength = Mpeg2Length + StuffingMask;

    /// <summary>The size of a MPEG-1 pack header.</summary>
    private const int Mpeg1Length = 12;

    /// <summary>The size of a MPEG-2 pack header before stuffing.</summary>
    private const int Mpeg2Length = 14;

    /// <summary>The high nibble identifying a MPEG-1 pack header.</summary>
    private const byte Mpeg1Prefix = 0x20;

    /// <summary>The mask isolating the MPEG-1 header identifier.</summary>
    private const byte Mpeg1PrefixMask = 0xF0;

    /// <summary>The high two bits identifying a MPEG-2 pack header.</summary>
    private const byte Mpeg2Prefix = 0x40;

    /// <summary>The mask isolating the MPEG-2 header identifier.</summary>
    private const byte Mpeg2PrefixMask = 0xC0;

    /// <summary>The mask for the MPEG-2 stuffing count.</summary>
    private const byte StuffingMask = 0x07;

    /// <summary>The offset of the first byte after the pack start code.</summary>
    private const int ClockStart = sizeof(uint);

    /// <summary>Reads the fixed header and verifies the selected markers.</summary>
    /// <param name="data">Bytes starting at the first byte of the pack start code.</param>
    /// <returns>The size including stuffing, or zero if the header is invalid.</returns>
    internal static int ReadLength(ReadOnlySpan<byte> data)
    {
        if (data.Length < Mpeg1Length)
        {
            return 0;
        }

        var clock = data[ClockStart];
        if ((clock & Mpeg1PrefixMask) == Mpeg1Prefix)
        {
            ReadOnlySpan<byte> markers = [0x01, 0x00, 0x01, 0x00, 0x01, 0x80, 0x00, 0x01];
            return HasMarkers(data[ClockStart..], markers) ? Mpeg1Length : 0;
        }

        return ReadMpeg2Length(data);
    }

    /// <summary>Checks the MPEG-2 pack header marker bits and stuffing bytes.</summary>
    /// <param name="data">Bytes starting at the first byte of the pack start code.</param>
    /// <returns>The size including stuffing, or zero if the header is invalid.</returns>
    private static int ReadMpeg2Length(ReadOnlySpan<byte> data)
    {
        if (data.Length < Mpeg2Length || (data[ClockStart] & Mpeg2PrefixMask) != Mpeg2Prefix)
        {
            return 0;
        }

        var stuffing = data[Mpeg2Length - 1] & StuffingMask;
        var length = Mpeg2Length + stuffing;
        ReadOnlySpan<byte> markers = [0x04, 0x00, 0x04, 0x00, 0x04, 0x01, 0x00, 0x00, 0x03, 0xF8];
        return data.Length >= length && HasMarkers(data[ClockStart..], markers) && !data.Slice(Mpeg2Length, stuffing).ContainsAnyExcept(byte.MaxValue)
            ? length
            : 0;
    }

    /// <summary>Checks that the header's required one bits are present.</summary>
    /// <param name="data">The bytes after the pack start code.</param>
    /// <param name="markers">The required one bits in each byte.</param>
    /// <returns>Whether all markers were set.</returns>
    private static bool HasMarkers(ReadOnlySpan<byte> data, ReadOnlySpan<byte> markers)
    {
        for (var index = 0; index < markers.Length; index++)
        {
            if ((data[index] & markers[index]) != markers[index])
            {
                return false;
            }
        }

        return true;
    }
}
