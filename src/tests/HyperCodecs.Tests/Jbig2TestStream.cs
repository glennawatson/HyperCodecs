// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Builds embedded JBIG2 segment streams for decoder error and composition tests.</summary>
internal static class Jbig2TestStream
{
    /// <summary>The page association used by most segments.</summary>
    internal const uint FirstPage = 1;

    /// <summary>The length of a page information payload.</summary>
    internal const int PageInformationLength = 19;

    /// <summary>The length of a region segment information field.</summary>
    internal const int RegionInformationLength = 17;

    /// <summary>The offset of the combination operator in the region information.</summary>
    internal const int OperatorOffset = 16;

    /// <summary>The first segment number.</summary>
    internal const uint FirstSegment = 0;

    /// <summary>The second segment number.</summary>
    internal const uint SecondSegment = 1;

    /// <summary>The third segment number.</summary>
    internal const uint ThirdSegment = 2;

    /// <summary>The fourth segment number.</summary>
    internal const uint FourthSegment = 3;

    /// <summary>The page flag bit that allows regions to override the combination operator.</summary>
    internal const byte OverrideFlag = 0x40;

    /// <summary>The page flag bit that sets the default pixel to black.</summary>
    internal const byte BlackFlag = 0x04;

    /// <summary>The retention bits position of the reference count byte.</summary>
    private const int CountShift = 5;

    /// <summary>The offset of the page flags in the page information.</summary>
    private const int PageFlagsOffset = 16;

    /// <summary>The offset of the striping field in the page information.</summary>
    private const int StripingOffset = 17;

    /// <summary>The offset of the page height in the page information.</summary>
    private const int HeightOffset = 4;

    /// <summary>The offset of the region x position.</summary>
    private const int RegionXOffset = 8;

    /// <summary>The offset of the region y position.</summary>
    private const int RegionYOffset = 12;

    /// <summary>Concatenates segments in order.</summary>
    /// <param name="parts">The segments.</param>
    /// <returns>The joined bytes.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Reads the type of the first region after the embedded page header.</summary>
    /// <param name="page">The encoded page.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The segment type, or zero when the segment is missing.</returns>
    internal static byte RegionType(ArrayBufferWriter<byte> page, CancellationToken token)
    {
        var reader = new Jbig2SegmentReader(page.WrittenSpan, embedded: true, token);
        return reader.TryRead(out _, token) && reader.TryRead(out var region, token) ? region.Type : (byte)0;
    }

    /// <summary>Builds one segment with its header.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="type">The segment type.</param>
    /// <param name="page">The page association, below 256.</param>
    /// <param name="data">The segment data.</param>
    /// <param name="references">The numbers of the referred-to segments, each below 256.</param>
    /// <returns>The header and data.</returns>
    internal static byte[] Segment(uint number, byte type, uint page, byte[] data, params byte[] references)
    {
        var header = new byte[sizeof(uint) + 1 + 1 + references.Length + 1 + sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(header, number);
        header[sizeof(uint)] = type;
        header[sizeof(uint) + 1] = (byte)(references.Length << CountShift);
        references.CopyTo(header, sizeof(uint) + 1 + 1);
        header[sizeof(uint) + 1 + 1 + references.Length] = (byte)page;
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(header.Length - sizeof(uint)), (uint)data.Length);
        return [.. header, .. data];
    }

    /// <summary>Builds a page information payload.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height, or the unknown marker.</param>
    /// <param name="flags">The page flags.</param>
    /// <param name="striping">The stripe information.</param>
    /// <returns>The payload.</returns>
    internal static byte[] PageInformation(uint width, uint height, byte flags, ushort striping)
    {
        var data = new byte[PageInformationLength];
        BinaryPrimitives.WriteUInt32BigEndian(data, width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(HeightOffset), height);
        data[PageFlagsOffset] = flags;
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(StripingOffset), striping);
        return data;
    }

    /// <summary>Builds a region information field.</summary>
    /// <param name="width">The region width.</param>
    /// <param name="height">The region height.</param>
    /// <param name="x">The horizontal position.</param>
    /// <param name="y">The vertical position.</param>
    /// <param name="combination">The combination operator.</param>
    /// <returns>The 17 bytes.</returns>
    internal static byte[] Region(uint width, uint height, uint x, uint y, byte combination)
    {
        var data = new byte[RegionInformationLength];
        BinaryPrimitives.WriteUInt32BigEndian(data, width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(HeightOffset), height);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(RegionXOffset), x);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(RegionYOffset), y);
        data[OperatorOffset] = combination;
        return data;
    }

    /// <summary>Builds an end-of-page segment.</summary>
    /// <param name="number">The segment number.</param>
    /// <returns>The segment.</returns>
    internal static byte[] EndOfPage(uint number) => Segment(number, SegmentPayloads.EndOfPage, FirstPage, []);

    /// <summary>Builds an end-of-stripe segment.</summary>
    /// <param name="number">The segment number.</param>
    /// <param name="row">The last row of the stripe.</param>
    /// <returns>The segment.</returns>
    internal static byte[] EndOfStripe(uint number, uint row)
    {
        var data = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(data, row);
        return Segment(number, SegmentPayloads.EndOfStripe, FirstPage, data);
    }

    /// <summary>Builds an arithmetic generic region payload whose coded pixels are all white.</summary>
    /// <param name="width">The region width.</param>
    /// <param name="height">The region height.</param>
    /// <param name="x">The horizontal position.</param>
    /// <param name="y">The vertical position.</param>
    /// <param name="combination">The combination operator.</param>
    /// <returns>The payload.</returns>
    internal static byte[] GenericRegion(uint width, uint height, uint x, uint y, byte combination) =>
        [.. Region(width, height, x, y, combination), 0x00, 0x03, 0xFF, 0xFD, 0xFF, 0x02, 0xFE, 0xFE, 0xFE, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
}
