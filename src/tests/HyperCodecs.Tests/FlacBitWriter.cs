// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes bits most significant first, the order FLAC uses, so tests can build frames that no encoder would write.</summary>
public sealed class FlacBitWriter
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes written so far, the last one possibly not full.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>The bits used in the last byte, 0 when it is full or there is none.</summary>
    private int _used;

    /// <summary>Writes the low bits of a number, the highest first.</summary>
    /// <param name="value">The number.</param>
    /// <param name="bits">The bits to write, 0 to 64.</param>
    public void Write(ulong value, int bits)
    {
        for (var bit = bits - 1; bit >= 0; bit--)
        {
            WriteBit(((value >> bit) & 1) != 0);
        }
    }

    /// <summary>Writes a signed number as two's complement in a number of bits.</summary>
    /// <param name="value">The number.</param>
    /// <param name="bits">The bits to write.</param>
    public void WriteSigned(long value, int bits) => Write((ulong)value, bits);

    /// <summary>Writes a count as that many zero bits and then a one.</summary>
    /// <param name="zeros">The zero bits.</param>
    public void WriteUnary(int zeros)
    {
        for (var index = 0; index < zeros; index++)
        {
            WriteBit(false);
        }

        WriteBit(true);
    }

    /// <summary>Writes a signed number with a Rice code, folding the sign into the lowest bit.</summary>
    /// <param name="value">The number.</param>
    /// <param name="parameter">The number of low bits.</param>
    public void WriteRice(int value, int parameter)
    {
        var folded = value >= 0 ? (uint)value << 1 : (((uint)(-(value + 1))) << 1) | 1;
        WriteUnary((int)(folded >> parameter));
        Write(folded & ((1UL << parameter) - 1), parameter);
    }

    /// <summary>Writes one bit.</summary>
    /// <param name="bit">The bit.</param>
    public void WriteBit(bool bit)
    {
        if (_used == 0)
        {
            _bytes.Add(0);
        }

        if (bit)
        {
            _bytes[^1] |= (byte)(1 << (ByteBits - 1 - _used));
        }

        _used = (_used + 1) % ByteBits;
    }

    /// <summary>Writes whole bytes, one after another.</summary>
    /// <param name="bytes">The bytes.</param>
    public void WriteBytes(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            Write(value, ByteBits);
        }
    }

    /// <summary>Pads with zero bits to a byte boundary.</summary>
    public void Align()
    {
        while (_used != 0)
        {
            WriteBit(false);
        }
    }

    /// <summary>Gets the bytes written, with the last one padded with zero bits.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToArray() => [.. _bytes];
}
