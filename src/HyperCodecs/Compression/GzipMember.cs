// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Checksums;
using HyperCodecs.Compression.Deflate;

namespace HyperCodecs.Compression;

/// <summary>Reads one RFC 1952 member without buffering the input in a stream.</summary>
internal static class GzipMember
{
    /// <summary>The gzip header without any optional fields.</summary>
    private const int HeaderBytes = 10;

    /// <summary>The offset of the optional-field flags.</summary>
    private const int FlagsOffset = 3;

    /// <summary>Gets the two magic bytes followed by the Deflate compression method.</summary>
    private static ReadOnlySpan<byte> Signature => [0x1F, 0x8B, 0x08];

    /// <summary>Checks the gzip CRC and ISIZE after decoding the exact expanded byte count.</summary>
    /// <param name="source">The complete gzip member.</param>
    /// <param name="destination">The exact expanded data length.</param>
    /// <param name="token">Cancels decompression and checksum validation.</param>
    /// <exception cref="InvalidDataException">The member size or checksum is invalid.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        const int TrailerBytes = sizeof(uint) + sizeof(uint);
        const int WindowBytes = 32_768;
        var header = ReadHeader(source, token);
        var reader = new LeastSignificantBitReader(source[header..]);
        DeflateBlocks.Decode(ref reader, destination, WindowBytes, token);
        var trailer = reader.ReadAligned(TrailerBytes);
        const int ByteBits = 8;
        if (header + (reader.BitPosition / ByteBits) != source.Length
            || BinaryPrimitives.ReadUInt32LittleEndian(trailer[sizeof(uint)..]) != (uint)destination.Length
            || BinaryPrimitives.ReadUInt32LittleEndian(trailer) != CyclicRedundancyCheck32.Compute(destination, token))
        {
            throw new InvalidDataException("The gzip member length or checksum is invalid.");
        }
    }

    /// <summary>Skips optional gzip metadata and validates FHCRC when present.</summary>
    /// <param name="source">The complete member.</param>
    /// <param name="token">Cancels a header checksum.</param>
    /// <returns>The start of raw Deflate data.</returns>
    /// <exception cref="InvalidDataException">The gzip header is not valid.</exception>
    private static int ReadHeader(ReadOnlySpan<byte> source, CancellationToken token)
    {
        const byte Reserved = 0b11100000;
        const byte Extra = 0b00100;
        const byte Name = 0b01000;
        const byte Comment = 0b10000;
        const byte HeaderCyclicRedundancyCheck = 0b00010;
        if (source.Length < HeaderBytes || !source.StartsWith(Signature) || (source[FlagsOffset] & Reserved) != 0)
        {
            throw new InvalidDataException("Invalid gzip header.");
        }

        var flags = source[FlagsOffset];
        var offset = (flags & Extra) != 0 ? SkipExtra(source) : HeaderBytes;
        offset = (flags & Name) != 0 ? SkipString(source, offset) : offset;
        offset = (flags & Comment) != 0 ? SkipString(source, offset) : offset;
        return (flags & HeaderCyclicRedundancyCheck) != 0 ? ValidateHeaderCyclicRedundancyCheck(source, offset, token) : offset;
    }

    /// <summary>Skips the gzip extra field after its two-byte length.</summary>
    /// <param name="source">The complete member.</param>
    /// <returns>The offset after the extra field.</returns>
    /// <exception cref="InvalidDataException">The extra field is truncated.</exception>
    private static int SkipExtra(ReadOnlySpan<byte> source)
    {
        const int Start = HeaderBytes + sizeof(ushort);
        if (source.Length < Start)
        {
            throw new InvalidDataException("Truncated gzip extra field.");
        }

        var end = Start + BinaryPrimitives.ReadUInt16LittleEndian(source[HeaderBytes..]);
        return end <= source.Length ? end : throw new InvalidDataException("Truncated gzip extra field.");
    }

    /// <summary>Skips a gzip name or comment including its zero terminator.</summary>
    /// <param name="source">The complete member.</param>
    /// <param name="offset">The start of the string.</param>
    /// <returns>The first byte after the terminator.</returns>
    /// <exception cref="InvalidDataException">The field is not terminated.</exception>
    private static int SkipString(ReadOnlySpan<byte> source, int offset)
    {
        var end = source[offset..].IndexOf((byte)0);
        return end >= 0 ? offset + end + 1 : throw new InvalidDataException("Unterminated gzip name or comment.");
    }

    /// <summary>Checks the low sixteen bits of the header's CRC-32.</summary>
    /// <param name="source">The complete member.</param>
    /// <param name="offset">The start of the stored header checksum.</param>
    /// <param name="token">Cancels the checksum calculation.</param>
    /// <returns>The start of the compressed data.</returns>
    /// <exception cref="InvalidDataException">The header checksum is invalid or truncated.</exception>
    private static int ValidateHeaderCyclicRedundancyCheck(ReadOnlySpan<byte> source, int offset, CancellationToken token)
    {
        if (source.Length - offset < sizeof(ushort)
            || BinaryPrimitives.ReadUInt16LittleEndian(source[offset..]) != (ushort)CyclicRedundancyCheck32.Compute(source[..offset], token))
        {
            throw new InvalidDataException("The gzip header checksum is invalid.");
        }

        return offset + sizeof(ushort);
    }
}
