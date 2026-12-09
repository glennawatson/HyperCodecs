// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes the bit level syntax of H.264: fixed width fields and Exp-Golomb codes.</summary>
internal sealed class H264BitWriter
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits of the word an Exp-Golomb code is built from.</summary>
    private const int WordBits = 64;

    /// <summary>The factor between a signed Exp-Golomb value and the code number that carries its magnitude.</summary>
    private const int Twice = 2;

    /// <summary>The bytes written so far, without the byte being filled.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>The byte being filled.</summary>
    private int _current;

    /// <summary>The number of bits of the current byte that are filled.</summary>
    private int _filled;

    /// <summary>Gets a value indicating whether the next bit starts a byte.</summary>
    internal bool IsAligned => _filled == 0;

    /// <summary>Writes one bit.</summary>
    /// <param name="value">Whether the bit is 1.</param>
    internal void WriteFlag(bool value)
    {
        _current = (_current << 1) | (value ? 1 : 0);
        _filled++;
        if (_filled != ByteBits)
        {
            return;
        }

        _bytes.Add((byte)_current);
        _current = 0;
        _filled = 0;
    }

    /// <summary>Writes a fixed width unsigned field, most significant bit first.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">The number of bits.</param>
    internal void WriteBits(uint value, int count)
    {
        for (var shift = count - 1; shift >= 0; shift--)
        {
            WriteFlag(((value >> shift) & 1) != 0);
        }
    }

    /// <summary>Writes an unsigned Exp-Golomb code.</summary>
    /// <param name="value">The value.</param>
    internal void WriteUnsignedExponentialGolomb(uint value)
    {
        var shifted = (ulong)value + 1;
        var bits = WordBits - System.Numerics.BitOperations.LeadingZeroCount(shifted);
        for (var zero = 1; zero < bits; zero++)
        {
            WriteFlag(false);
        }

        for (var shift = bits - 1; shift >= 0; shift--)
        {
            WriteFlag(((shifted >> shift) & 1) != 0);
        }
    }

    /// <summary>Writes a signed Exp-Golomb code.</summary>
    /// <param name="value">The value.</param>
    internal void WriteSignedExponentialGolomb(int value) => WriteUnsignedExponentialGolomb(value > 0 ? (uint)((Twice * value) - 1) : (uint)(-Twice * value));

    /// <summary>Writes zero bits until the next bit starts a byte.</summary>
    internal void AlignWithZeros()
    {
        while (_filled != 0)
        {
            WriteFlag(false);
        }
    }

    /// <summary>Writes the stop bit and the zero bits that fill the last byte, and gives the bytes.</summary>
    /// <returns>The payload.</returns>
    internal byte[] FinishWithStopBit()
    {
        WriteFlag(true);
        AlignWithZeros();
        return [.. _bytes];
    }

    /// <summary>Gives the bytes written, which must end on a byte boundary.</summary>
    /// <returns>The payload.</returns>
    internal byte[] ToArray()
    {
        AlignWithZeros();
        return [.. _bytes];
    }
}
