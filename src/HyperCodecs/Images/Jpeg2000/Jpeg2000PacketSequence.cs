// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Tracks SOP sequence numbers for packets in one tile (T.800 A.8.1).</summary>
/// <param name="markers">The packet markers enabled by COD.</param>
internal ref struct Jpeg2000PacketSequence(Jpeg2000PacketMarkers markers)
{
    /// <summary>The size of an empty packet with both SOP and EPH.</summary>
    internal const int MarkedEmptySize = StartLength + 1 + sizeof(ushort);

    /// <summary>The SOP marker and length in network byte order.</summary>
    internal const uint StartSegment = 0xFF91_0004;

    /// <summary>The length of an SOP segment including the marker and sequence number.</summary>
    internal const int StartLength = sizeof(uint) + sizeof(ushort);

    /// <summary>The first eight bytes of a marked empty packet before inserting Nsop.</summary>
    private const ulong EmptyPrefix = 0xFF91_0004_0000_00FF;

    /// <summary>The first eight bytes checked for an empty packet, excluding its seven padding bits.</summary>
    private const ulong EmptyMask = 0xFFFF_FFFF_FFFF_80FF;

    /// <summary>The low byte of EPH that follows the eight-byte prefix.</summary>
    private const byte EndSuffix = 0x92;

    /// <summary>The position of Nsop in the eight-byte big-endian packet prefix.</summary>
    private const int SequenceShift = 16;

    /// <summary>The next packet's sequence number modulo 65536.</summary>
    private ushort _sequence;

    /// <summary>Gets the packet markers enabled by COD.</summary>
    internal readonly Jpeg2000PacketMarkers Markers { get; } = markers;

    /// <summary>Gets whether each packet header ends with EPH.</summary>
    internal readonly bool RequiresEndOfPacketHeader => (Markers & Jpeg2000PacketMarkers.EndHeader) != 0;

    /// <summary>Consumes the optional SOP and advances the sequence even if the packet has no marker.</summary>
    /// <param name="source">The packet including any leading marker.</param>
    /// <returns>The bytes consumed before the packet header.</returns>
    /// <exception cref="InvalidDataException">A present SOP has an invalid length or sequence number.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadStart(ReadOnlySpan<byte> source) => ReadStart(source, false, out _);

    /// <summary>Reads SOP unless packed headers already announced an empty packet before this tile-part.</summary>
    /// <param name="source">The packet body before consuming any marker.</param>
    /// <param name="canDefer">Whether the marker may belong to a later packet in the new tile-part.</param>
    /// <param name="deferred">Whether an SOP for a different sequence number was left unconsumed.</param>
    /// <returns>The bytes consumed before the packet body.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadStart(ReadOnlySpan<byte> source, bool canDefer, out bool deferred)
    {
        deferred = false;
        if ((Markers & Jpeg2000PacketMarkers.Start) == 0)
        {
            return 0;
        }

        var expected = _sequence;
        _sequence = unchecked((ushort)(expected + 1));
        if (canDefer && source.Length >= StartLength && BinaryPrimitives.ReadUInt32BigEndian(source) == StartSegment
            && BinaryPrimitives.ReadUInt16BigEndian(source[sizeof(uint)..]) != expected)
        {
            deferred = true;
            return 0;
        }

        return source.StartsWith<byte>([0xFF, 0x91]) ? ReadPresentStart(source, expected) : 0;
    }

    /// <summary>Skips complete SOP, empty header and EPH records without visiting coefficient geometry.</summary>
    /// <param name="source">The remaining packet bytes in a tile that allows SOP and requires EPH.</param>
    /// <param name="remaining">The maximum number of precinct packets to read before returning.</param>
    /// <returns>The number of records that matched, including their expected Nsop values.</returns>
    internal int SkipMarkedEmpty(ReadOnlySpan<byte> source, int remaining)
    {
        var limit = Math.Min(remaining, source.Length / MarkedEmptySize);
        var count = 0;
        var expected = _sequence;
        while (count < limit)
        {
            var prefix = BinaryPrimitives.ReadUInt64BigEndian(source);
            if ((prefix & EmptyMask) != (EmptyPrefix | ((ulong)expected << SequenceShift)) || source[sizeof(ulong)] != EndSuffix)
            {
                break;
            }

            count++;
            expected = unchecked((ushort)(expected + 1));
            source = source[MarkedEmptySize..];
        }

        _sequence = expected;
        return count;
    }

    /// <summary>Checks the length and Nsop fields of a detected SOP segment.</summary>
    /// <param name="source">The bytes beginning with SOP.</param>
    /// <param name="expected">The expected sequence number.</param>
    /// <returns>The length of the valid segment.</returns>
    /// <exception cref="InvalidDataException">The marker length or sequence does not match.</exception>
    private static int ReadPresentStart(ReadOnlySpan<byte> source, ushort expected) =>
        source.Length >= StartLength
            && BinaryPrimitives.ReadUInt32BigEndian(source) == StartSegment
            && BinaryPrimitives.ReadUInt16BigEndian(source[sizeof(uint)..]) == expected
            ? StartLength
            : throw new InvalidDataException("Invalid JPEG 2000 start-of-packet length or sequence number.");
}
