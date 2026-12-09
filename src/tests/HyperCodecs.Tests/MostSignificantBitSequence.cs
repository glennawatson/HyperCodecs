// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds a test bitstream, most significant bit first.</summary>
internal sealed class MostSignificantBitSequence
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The high bit of a byte.</summary>
    private const int HighBit = 0x80;

    /// <summary>The written bits.</summary>
    private readonly List<bool> _bits = [];

    /// <summary>Gets the number of bits written so far.</summary>
    internal int BitCount => _bits.Count;

    /// <summary>Appends the low bits of a value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">The number of low bits to write.</param>
    /// <returns>This sequence.</returns>
    internal MostSignificantBitSequence Write(ulong value, int count)
    {
        for (var bit = count - 1; bit >= 0; bit--)
        {
            _bits.Add(((value >> bit) & 1) != 0);
        }

        return this;
    }

    /// <summary>Appends whole bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>This sequence.</returns>
    internal MostSignificantBitSequence WriteBytes(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            _ = Write(value, ByteBits);
        }

        return this;
    }

    /// <summary>Pads with zero bits to the next byte boundary.</summary>
    /// <returns>This sequence.</returns>
    internal MostSignificantBitSequence Align()
    {
        while (_bits.Count % ByteBits != 0)
        {
            _bits.Add(false);
        }

        return this;
    }

    /// <summary>Packs the bits into bytes, padding the last byte with zeros.</summary>
    /// <returns>The packed bytes.</returns>
    internal byte[] ToArray()
    {
        var bytes = new byte[(_bits.Count + ByteBits - 1) / ByteBits];
        for (var index = 0; index < _bits.Count; index++)
        {
            if (_bits[index])
            {
                bytes[index / ByteBits] |= (byte)(HighBit >> (index % ByteBits));
            }
        }

        return bytes;
    }
}
