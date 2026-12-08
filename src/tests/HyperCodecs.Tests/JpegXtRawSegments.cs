// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Builds raw JPEG marker sequences for tests of the JPEG XT marker walker.</summary>
internal static class JpegXtRawSegments
{
    /// <summary>The application marker that carries JPEG XT boxes.</summary>
    internal const byte Application11 = 0xEB;

    /// <summary>The start-of-scan marker.</summary>
    internal const byte StartOfScan = 0xDA;

    /// <summary>The offset of the box length within an APP11 marker, from the first marker byte.</summary>
    internal const int BoxLengthOffset = 12;

    /// <summary>The offset of the box type within an APP11 marker, from the first marker byte.</summary>
    internal const int BoxTypeOffset = BoxLengthOffset + sizeof(uint);

    /// <summary>The offset of the box content within an APP11 marker, from the first marker byte.</summary>
    internal const int BoxContentOffset = BoxTypeOffset + sizeof(uint);

    /// <summary>The offset of the box instance within the segment payload.</summary>
    private const int InstanceOffset = sizeof(ushort);

    /// <summary>The offset of the fragment sequence within the segment payload.</summary>
    private const int SequenceOffset = InstanceOffset + sizeof(ushort);

    /// <summary>The offset of the box length within the segment payload.</summary>
    private const int LengthOffset = SequenceOffset + sizeof(uint);

    /// <summary>The offset of the box type within the segment payload.</summary>
    private const int TypeOffset = LengthOffset + sizeof(uint);

    /// <summary>The offset of the extended box length within the segment payload.</summary>
    private const int ExtendedLengthOffset = TypeOffset + sizeof(uint);

    /// <summary>The offset of the box content within the segment payload when the length is extended.</summary>
    private const int ExtendedContentOffset = ExtendedLengthOffset + sizeof(ulong);

    /// <summary>The number of bytes covered by a regular box header.</summary>
    private const int BoxHeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>Gets the start-of-image marker bytes.</summary>
    internal static ReadOnlySpan<byte> StartOfImage => [0xFF, 0xD8];

    /// <summary>Gets the end-of-image marker bytes.</summary>
    internal static ReadOnlySpan<byte> EndOfImage => [0xFF, 0xD9];

    /// <summary>Wraps a payload in a marker with a length field.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="payload">The segment payload.</param>
    /// <returns>The marker segment.</returns>
    internal static byte[] Segment(byte marker, ReadOnlySpan<byte> payload)
    {
        var segment = new byte[sizeof(uint) + payload.Length];
        segment[0] = 0xFF;
        segment[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(sizeof(ushort)), (ushort)(sizeof(ushort) + payload.Length));
        payload.CopyTo(segment.AsSpan(sizeof(uint)));
        return segment;
    }

    /// <summary>Concatenates byte sequences.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The joined bytes.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Writes an APP11 packet that uses the extended eight-byte box length.</summary>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The box payload.</param>
    /// <param name="length">The logical box length to declare.</param>
    /// <returns>The marker segment.</returns>
    internal static byte[] ExtendedPacket(ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload, ulong length)
    {
        var content = new byte[ExtendedContentOffset + payload.Length];
        "JP"u8.CopyTo(content);
        BinaryPrimitives.WriteUInt16BigEndian(content.AsSpan(InstanceOffset), 1);
        BinaryPrimitives.WriteUInt32BigEndian(content.AsSpan(SequenceOffset), 1);
        BinaryPrimitives.WriteUInt32BigEndian(content.AsSpan(LengthOffset), 1);
        type.CopyTo(content.AsSpan(TypeOffset));
        BinaryPrimitives.WriteUInt64BigEndian(content.AsSpan(ExtendedLengthOffset), length);
        payload.CopyTo(content.AsSpan(ExtendedContentOffset));
        return Segment(Application11, content);
    }

    /// <summary>Gets the declared box length for a payload.</summary>
    /// <param name="payloadLength">The payload length.</param>
    /// <returns>The box length including its type and length fields.</returns>
    internal static ulong BoxLength(int payloadLength) => (ulong)(BoxHeaderBytes + payloadLength);
}
