// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Writes Ogg pages with the lacing and flags that the reader looks at, without checksums, which the reader does not check.</summary>
internal static class OggTestPages
{
    /// <summary>The flag of a page whose first packet continues the page before.</summary>
    internal const byte Continued = 1;

    /// <summary>The flag of the first page of a stream.</summary>
    internal const byte First = 2;

    /// <summary>The bytes of a page header before its segment table.</summary>
    private const int HeaderBytes = 27;

    /// <summary>The value of a segment that continues its packet.</summary>
    private const int FullSegment = 255;

    /// <summary>The index of the flags in the header.</summary>
    private const int FlagsAt = 5;

    /// <summary>The index of the granule position in the header.</summary>
    private const int GranuleAt = 6;

    /// <summary>The index of the stream number in the header.</summary>
    private const int SerialAt = 14;

    /// <summary>The index of the page number in the header.</summary>
    private const int SequenceAt = 18;

    /// <summary>The index of the segment count in the header.</summary>
    private const int SegmentsAt = 26;

    /// <summary>The most segments of a page.</summary>
    private const int MostSegments = 255;

    /// <summary>The byte that fills packet bodies.</summary>
    private const byte Filler = 0x5A;

    /// <summary>Writes a page that holds whole packets.</summary>
    /// <param name="serial">The stream number.</param>
    /// <param name="flags">The page flags.</param>
    /// <param name="granule">The granule position.</param>
    /// <param name="sequence">The page number.</param>
    /// <param name="packets">The packets.</param>
    /// <returns>The page.</returns>
    internal static byte[] Page(uint serial, byte flags, long granule, uint sequence, params byte[][] packets)
    {
        List<byte> lacing = [];
        foreach (var packet in packets)
        {
            lacing.AddRange(Lacing(packet.Length, true));
        }

        return Assemble(serial, flags, granule, sequence, lacing, [.. packets.SelectMany(static packet => packet)]);
    }

    /// <summary>Writes the pages of one packet that is longer than a page can hold.</summary>
    /// <param name="serial">The stream number.</param>
    /// <param name="sequence">The page number of the first page.</param>
    /// <param name="granule">The granule position of the last page.</param>
    /// <param name="length">The length of the packet.</param>
    /// <returns>The pages.</returns>
    internal static byte[] SplitPackets(uint serial, uint sequence, long granule, int length)
    {
        var lacing = Lacing(length, true);
        var body = Body(length);
        List<byte> pages = [];
        var segment = 0;
        var offset = 0;
        var number = sequence;
        while (segment < lacing.Count)
        {
            var count = Math.Min(MostSegments, lacing.Count - segment);
            var part = lacing.GetRange(segment, count);
            var size = part.Sum(static value => value);
            pages.AddRange(Assemble(serial, segment == 0 ? (byte)0 : Continued, segment + count >= lacing.Count ? granule : -1, number, part, body.AsSpan(offset, size).ToArray()));
            segment += count;
            offset += size;
            number++;
        }

        return [.. pages];
    }

    /// <summary>Writes the pages of one packet that is longer than a page can hold, giving every page its own granule position.</summary>
    /// <param name="serial">The stream number.</param>
    /// <param name="sequence">The page number of the first page.</param>
    /// <param name="granules">The granule position of each page; there must be as many as the packet needs.</param>
    /// <param name="length">The length of the packet.</param>
    /// <returns>The pages.</returns>
    internal static byte[] SplitPacketsWithGranules(uint serial, uint sequence, long[] granules, int length)
    {
        var lacing = Lacing(length, true);
        var body = Body(length);
        List<byte> pages = [];
        var segment = 0;
        var offset = 0;
        var number = sequence;
        var page = 0;
        while (segment < lacing.Count)
        {
            var count = Math.Min(MostSegments, lacing.Count - segment);
            var part = lacing.GetRange(segment, count);
            var size = part.Sum(static value => value);
            pages.AddRange(Assemble(serial, segment == 0 ? (byte)0 : Continued, granules[page], number, part, body.AsSpan(offset, size).ToArray()));
            segment += count;
            offset += size;
            number++;
            page++;
        }

        return [.. pages];
    }

    /// <summary>Makes a packet body.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Body(int length)
    {
        var body = new byte[length];
        body.AsSpan().Fill(Filler);
        return body;
    }

    /// <summary>Makes the lacing values of a packet.</summary>
    /// <param name="length">The length of the packet.</param>
    /// <param name="ended">Whether the packet ends on this page.</param>
    /// <returns>The lacing values.</returns>
    private static List<byte> Lacing(int length, bool ended)
    {
        List<byte> values = [];
        var remaining = length;
        while (remaining >= FullSegment)
        {
            values.Add(FullSegment);
            remaining -= FullSegment;
        }

        if (ended)
        {
            values.Add((byte)remaining);
        }

        return values;
    }

    /// <summary>Writes a page header and joins the lacing and the body to it.</summary>
    /// <param name="serial">The stream number.</param>
    /// <param name="flags">The page flags.</param>
    /// <param name="granule">The granule position.</param>
    /// <param name="sequence">The page number.</param>
    /// <param name="lacing">The lacing values.</param>
    /// <param name="body">The body.</param>
    /// <returns>The page.</returns>
    private static byte[] Assemble(uint serial, byte flags, long granule, uint sequence, List<byte> lacing, byte[] body)
    {
        var page = new byte[HeaderBytes + lacing.Count + body.Length];
        "OggS"u8.CopyTo(page);
        page[FlagsAt] = flags;
        BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(GranuleAt), granule);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(SerialAt), serial);
        BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(SequenceAt), sequence);
        page[SegmentsAt] = (byte)lacing.Count;
        lacing.CopyTo(page, HeaderBytes);
        body.CopyTo(page, HeaderBytes + lacing.Count);
        return page;
    }
}
