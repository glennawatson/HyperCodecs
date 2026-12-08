// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads a packed packet header, discarding the stuffed bit after an FF byte.</summary>
/// <param name="source">The packet bytes.</param>
internal ref struct Jpeg2000PacketHeaderBits(ReadOnlySpan<byte> source)
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The encoded bytes in the packet header.</summary>
    private readonly ReadOnlySpan<byte> _source = source;

    /// <summary>The packet byte cursor.</summary>
    private int _offset;

    /// <summary>The unconsumed bits in the current byte.</summary>
    private int _remaining;

    /// <summary>The most recently read byte.</summary>
    private byte _byte;

    /// <summary>Gets whether running out of bytes means physical truncation.</summary>
    internal bool Abbreviated { get; init; }

    /// <summary>Reads the next bit.</summary>
    /// <returns>The bit value.</returns>
    internal int ReadBit()
    {
        if (_remaining == 0)
        {
            Refill();
        }

        _remaining--;
        return (_byte >> _remaining) & 1;
    }

    /// <summary>Reads a binary value.</summary>
    /// <param name="count">The number of bits to read.</param>
    /// <returns>The binary value.</returns>
    internal int ReadBits(int count)
    {
        var value = 0;
        for (var index = 0; index < count; index++)
        {
            value = (value << 1) | ReadBit();
        }

        return value;
    }

    /// <summary>Reads a bounded run of bits up to the opposite bit.</summary>
    /// <param name="bit">The contents of the run.</param>
    /// <param name="limit">The maximum permitted run length.</param>
    /// <returns>The number of matching bits consumed.</returns>
    /// <exception cref="InvalidDataException">The run exceeds its limit.</exception>
    internal int ReadUnary(int bit, int limit)
    {
        var count = 0;
        while (ReadBit() == bit)
        {
            if (count == limit)
            {
                throw new InvalidDataException("Overlong JPEG 2000 packet header codeword.");
            }

            count++;
        }

        return count;
    }

    /// <summary>Consumes alignment padding and any required EPH (T.800 A.8.2 and B.10.1).</summary>
    /// <param name="requiresEndOfPacketHeader">Whether COD requires the EPH delimiter.</param>
    /// <returns>The packet body offset.</returns>
    /// <exception cref="InvalidDataException">The required EPH marker is missing.</exception>
    internal int EndHeader(bool requiresEndOfPacketHeader)
    {
        if (_byte == 0xFF)
        {
            Refill();
        }

        return Jpeg2000Packet.FinishHeader(_source, _offset, requiresEndOfPacketHeader, Abbreviated);
    }

    /// <summary>Reads and validates the next byte, including any stuffed bit.</summary>
    /// <exception cref="InvalidDataException">The packet header is truncated or has a nonzero stuffed bit.</exception>
    /// <exception cref="EndOfStreamException">An abbreviated packet ends in its header.</exception>
    private void Refill()
    {
        if (_offset >= _source.Length)
        {
            if (Abbreviated)
            {
                throw new EndOfStreamException("The embedded JPEG 2000 packet ends inside its header.");
            }

            throw new InvalidDataException("Truncated JPEG 2000 packet header.");
        }

        _remaining = _byte == 0xFF ? ByteBits - 1 : ByteBits;
        _byte = _source[_offset];
        _offset++;
        if (_remaining != ByteBits && _byte >= 0x80)
        {
            throw new InvalidDataException("Invalid JPEG 2000 packet bit stuffing.");
        }
    }
}
