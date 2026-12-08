// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes the bits of a hand-made MPEG-4 stream, most significant bit first.</summary>
internal sealed class Mpeg4TestBits
{
    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of the 0, 0, 1 prefix of a start code.</summary>
    private const int StartCodePrefixBits = 24;

    /// <summary>The bytes written so far; the last one may be partly filled.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>The bits used in the last byte, from 0 for a whole byte to 7.</summary>
    private int _used;

    /// <summary>Gets the number of bits written.</summary>
    internal int Count => (_bytes.Count * ByteBits) - ((ByteBits - _used) % ByteBits);

    /// <summary>Writes the low bits of a value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">How many bits to write, from 0 to 32.</param>
    internal void Write(long value, int count)
    {
        for (var shift = count - 1; shift >= 0; shift--)
        {
            WriteBit(((value >> shift) & 1) != 0);
        }
    }

    /// <summary>Writes one bit.</summary>
    /// <param name="value">The bit.</param>
    internal void Flag(bool value) => WriteBit(value);

    /// <summary>Writes a one, the marker bit of the standard.</summary>
    internal void Marker() => WriteBit(true);

    /// <summary>Writes a variable-length code given by its tables.</summary>
    /// <param name="lengths">The code lengths of the symbols.</param>
    /// <param name="codes">The code words of the symbols.</param>
    /// <param name="symbol">The symbol.</param>
    internal void Code(ReadOnlySpan<byte> lengths, ReadOnlySpan<uint> codes, int symbol) => Write(codes[symbol], lengths[symbol]);

    /// <summary>Writes another stream's bits.</summary>
    /// <param name="other">The stream.</param>
    internal void Append(Mpeg4TestBits other)
    {
        var bytes = other.ToArray();
        var count = other.Count;
        for (var index = 0; index < count; index++)
        {
            WriteBit((bytes[index / ByteBits] & (1 << (ByteBits - 1 - (index % ByteBits)))) != 0);
        }
    }

    /// <summary>Writes a zero bit and then ones up to the next byte boundary, the stuffing before a start code or marker.</summary>
    internal void Stuff()
    {
        WriteBit(false);
        while (_used != 0)
        {
            WriteBit(true);
        }
    }

    /// <summary>Writes zero bits up to the next byte boundary.</summary>
    internal void Pad()
    {
        while (_used != 0)
        {
            WriteBit(false);
        }
    }

    /// <summary>Writes a start code: the three bytes 0, 0, 1 and the code, from a byte boundary.</summary>
    /// <param name="code">The code byte.</param>
    internal void StartCode(byte code)
    {
        Pad();
        Write(1, StartCodePrefixBits);
        Write(code, ByteBits);
    }

    /// <summary>Gets the bytes, with the last one padded with zero bits.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] ToArray() => [.. _bytes];

    /// <summary>Writes one bit.</summary>
    /// <param name="value">The bit.</param>
    private void WriteBit(bool value)
    {
        if (_used == 0)
        {
            _bytes.Add(0);
        }

        if (value)
        {
            _bytes[^1] |= (byte)(1 << (ByteBits - 1 - _used));
        }

        _used = (_used + 1) % ByteBits;
    }
}
