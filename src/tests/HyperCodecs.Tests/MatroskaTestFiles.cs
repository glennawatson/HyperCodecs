// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Builds small Matroska files from their elements so a test can say exactly what the file holds.</summary>
internal static class MatroskaTestFiles
{
    /// <summary>The identifier of the EBML header.</summary>
    internal const uint Header = 0x1A45DFA3;

    /// <summary>The identifier of the segment.</summary>
    internal const uint Segment = 0x18538067;

    /// <summary>The identifier of the segment information.</summary>
    internal const uint Information = 0x1549A966;

    /// <summary>The identifier of the tracks.</summary>
    internal const uint Tracks = 0x1654AE6B;

    /// <summary>The identifier of a cluster.</summary>
    internal const uint Cluster = 0x1F43B675;

    /// <summary>The identifier of a cluster timestamp.</summary>
    internal const uint ClusterTimestamp = 0xE7;

    /// <summary>The identifier of a simple block.</summary>
    internal const uint SimpleBlock = 0xA3;

    /// <summary>The identifier of a block group.</summary>
    internal const uint BlockGroup = 0xA0;

    /// <summary>The identifier of a block.</summary>
    internal const uint Block = 0xA1;

    /// <summary>The identifier of a block duration.</summary>
    internal const uint BlockDuration = 0x9B;

    /// <summary>The identifier of a reference block.</summary>
    internal const uint ReferenceBlock = 0xFB;

    /// <summary>The identifier of an element that the reader does not know.</summary>
    internal const uint Unknown = 0xEC;

    /// <summary>The track type of sound.</summary>
    private const int SoundType = 2;

    /// <summary>The track type of pictures.</summary>
    private const int PictureType = 1;

    /// <summary>The bytes of the size field of every element made here.</summary>
    private const int SizeBytes = 8;

    /// <summary>The first byte of an eight byte size field.</summary>
    private const byte EightByteMarker = 0x01;

    /// <summary>The bytes of an element that follow the marker in an unknown size.</summary>
    private const int UnknownFill = 7;

    /// <summary>The bytes of a block header: track number, timestamp and flags.</summary>
    private const int BlockHeaderBytes = 4;

    /// <summary>The marker bit of a one byte track number.</summary>
    private const int TrackMarker = 0x80;

    /// <summary>Makes an element with a known size.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="parts">The pieces of the content.</param>
    /// <returns>The element.</returns>
    internal static byte[] Element(uint identifier, params byte[][] parts)
    {
        var content = Join(parts);
        var size = new byte[SizeBytes];
        BinaryPrimitives.WriteUInt64BigEndian(size, (ulong)content.Length);
        size[0] = EightByteMarker;
        return [.. IdentifierBytes(identifier), .. size, .. content];
    }

    /// <summary>Makes an element that says its size is not known.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="parts">The pieces of the content.</param>
    /// <returns>The element.</returns>
    internal static byte[] UnknownSize(uint identifier, params byte[][] parts) =>
        [.. IdentifierBytes(identifier), EightByteMarker, .. Enumerable.Repeat(byte.MaxValue, UnknownFill), .. Join(parts)];

    /// <summary>Makes an element whose size says it is bigger than its content.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="size">The size to say.</param>
    /// <param name="content">The content that is really there.</param>
    /// <returns>The element.</returns>
    internal static byte[] OverstatedSize(uint identifier, ulong size, byte[] content)
    {
        var field = new byte[SizeBytes];
        BinaryPrimitives.WriteUInt64BigEndian(field, size);
        field[0] = EightByteMarker;
        return [.. IdentifierBytes(identifier), .. field, .. content];
    }

    /// <summary>Makes a number element.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="value">The number.</param>
    /// <returns>The element.</returns>
    internal static byte[] Number(uint identifier, ulong value)
    {
        var bytes = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return Element(identifier, bytes);
    }

    /// <summary>Makes a text element.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="text">The text.</param>
    /// <returns>The element.</returns>
    internal static byte[] Text(uint identifier, string text) => Element(identifier, Encoding.ASCII.GetBytes(text));

    /// <summary>Makes a floating point element of eight bytes.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="value">The number.</param>
    /// <returns>The element.</returns>
    internal static byte[] Float(uint identifier, double value)
    {
        var bytes = new byte[sizeof(double)];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        return Element(identifier, bytes);
    }

    /// <summary>Makes the EBML header of a Matroska file.</summary>
    /// <returns>The header.</returns>
    internal static byte[] EbmlHeader() => Element(Header, Text(0x4282, "matroska"));

    /// <summary>Makes a track entry for a sound track.</summary>
    /// <param name="number">The track number.</param>
    /// <param name="codec">The codec name.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="rate">The samples a second.</param>
    /// <param name="bits">The bits of a sample, or 0 to leave it out.</param>
    /// <param name="configuration">The codec private data, or empty to leave it out.</param>
    /// <returns>The track entry.</returns>
    internal static byte[] SoundTrack(int number, string codec, int channels, int rate, int bits, byte[] configuration) =>
        Element(
            0xAE,
            Number(0xD7, (ulong)number),
            Number(0x83, SoundType),
            Text(0x86, codec),
            configuration.Length == 0 ? [] : Element(0x63A2, configuration),
            Element(0xE1, Float(0xB5, rate), Number(0x9F, (ulong)channels), bits == 0 ? [] : Number(0x6264, (ulong)bits)));

    /// <summary>Makes a track entry for a picture track.</summary>
    /// <param name="number">The track number.</param>
    /// <param name="codec">The codec name.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The track entry.</returns>
    internal static byte[] PictureTrack(int number, string codec, int width, int height) =>
        Element(
            0xAE,
            Number(0xD7, (ulong)number),
            Number(0x83, PictureType),
            Text(0x86, codec),
            Element(0xE0, Number(0xB0, (ulong)width), Number(0xBA, (ulong)height)));

    /// <summary>Makes a block: the track number, the time from the start of the cluster, the flags and the frame.</summary>
    /// <param name="track">The track number.</param>
    /// <param name="timestamp">The time from the start of the cluster, in timestamp units.</param>
    /// <param name="flags">The flags.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The block content.</returns>
    internal static byte[] BlockContent(int track, int timestamp, byte flags, byte[] frame)
    {
        var header = new byte[BlockHeaderBytes];
        header[0] = (byte)(TrackMarker | track);
        BinaryPrimitives.WriteInt16BigEndian(header.AsSpan(1), (short)timestamp);
        header[BlockHeaderBytes - 1] = flags;
        return [.. header, .. frame];
    }

    /// <summary>Makes a segment holding the parts and puts the EBML header in front.</summary>
    /// <param name="parts">The elements of the segment.</param>
    /// <returns>The file.</returns>
    internal static byte[] File(params byte[][] parts) => [.. EbmlHeader(), .. Element(Segment, parts)];

    /// <summary>Makes a segment of unknown size holding the parts and puts the EBML header in front.</summary>
    /// <param name="parts">The elements of the segment.</param>
    /// <returns>The file.</returns>
    internal static byte[] UnknownSizeFile(params byte[][] parts) => [.. EbmlHeader(), .. UnknownSize(Segment, parts)];

    /// <summary>Joins pieces of bytes.</summary>
    /// <param name="parts">The pieces.</param>
    /// <returns>The joined bytes.</returns>
    private static byte[] Join(byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Gets the big-endian bytes of an identifier without its leading zero bytes.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The bytes.</returns>
    private static byte[] IdentifierBytes(uint identifier)
    {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, identifier);
        var skip = 0;
        while (skip < bytes.Length - 1 && bytes[skip] == 0)
        {
            skip++;
        }

        return bytes[skip..];
    }
}
