// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Tests;

/// <summary>Writes a VP9 boolean-coded partition with the arithmetic coder of section 9.2 run in the encoding direction.</summary>
internal sealed class Vp9TestBoolWriter
{
    /// <summary>The probability of an equiprobable bit.</summary>
    private const int Half = 128;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits flushed at the end to push every pending bit out.</summary>
    private const int FlushBits = 32;

    /// <summary>The bits of the interval low value kept pending.</summary>
    private const int PendingBits = 24;

    /// <summary>The initial bit count, which delays output until a byte is complete.</summary>
    private const int InitialCount = -24;

    /// <summary>The mask selecting the carry bit of the low value.</summary>
    private const uint CarryMask = 0x8000_0000;

    /// <summary>The mask keeping the pending bits of the low value.</summary>
    private const uint PendingMask = 0xFF_FFFF;

    /// <summary>The bytes written so far.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>The low end of the interval.</summary>
    private uint _low;

    /// <summary>The width of the interval.</summary>
    private uint _range = byte.MaxValue;

    /// <summary>The count of bits before the next byte is complete.</summary>
    private int _count = InitialCount;

    /// <summary>Initializes a new instance of the <see cref="Vp9TestBoolWriter"/> class and writes the zero marker bit.</summary>
    internal Vp9TestBoolWriter() => Write(false, Half);

    /// <summary>Writes one boolean with a probability that it is zero.</summary>
    /// <param name="bit">The value.</param>
    /// <param name="probability">The probability of zero, scaled to 256.</param>
    internal void Write(bool bit, int probability)
    {
        var split = 1 + (((_range - 1) * (uint)probability) >> ByteBits);
        var range = split;
        if (bit)
        {
            _low += split;
            range = _range - split;
        }

        var shift = BitOperations.LeadingZeroCount(range) - PendingBits;
        _range = range << shift;
        _count += shift;
        if (_count >= 0)
        {
            var offset = shift - _count;
            if (((_low << (offset - 1)) & CarryMask) != 0)
            {
                PropagateCarry();
            }

            _bytes.Add((byte)(_low >> (PendingBits - offset)));
            _low <<= offset;
            shift = _count;
            _low &= PendingMask;
            _count -= ByteBits;
        }

        _low <<= shift;
    }

    /// <summary>Writes one equiprobable bit.</summary>
    /// <param name="bit">The value.</param>
    internal void WriteBit(bool bit) => Write(bit, Half);

    /// <summary>Writes an equiprobable literal, most significant bit first.</summary>
    /// <param name="value">The value.</param>
    /// <param name="width">The number of bits.</param>
    internal void WriteLiteral(int value, int width)
    {
        for (var shift = width - 1; shift >= 0; shift--)
        {
            WriteBit(((value >> shift) & 1) != 0);
        }
    }

    /// <summary>Flushes the coder and returns the partition.</summary>
    /// <returns>The bytes of the partition.</returns>
    internal byte[] Finish()
    {
        for (var index = 0; index < FlushBits; index++)
        {
            WriteBit(false);
        }

        return [.. _bytes];
    }

    /// <summary>Adds a carry into the bytes already written.</summary>
    private void PropagateCarry()
    {
        var index = _bytes.Count - 1;
        while (index >= 0 && _bytes[index] == byte.MaxValue)
        {
            _bytes[index] = 0;
            index--;
        }

        _bytes[index]++;
    }
}
