// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes a Zstandard backward bitstream from the values in the order a decoder reads them.</summary>
internal sealed class ZstandardReverseBitWriter
{
    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits in the order they are read, the first bit read first.</summary>
    private readonly List<bool> _bits = [];

    /// <summary>Appends a value, its highest bit first, as a decoder reads it.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">The number of bits.</param>
    /// <returns>The writer.</returns>
    internal ZstandardReverseBitWriter Bits(uint value, int count)
    {
        for (var bit = count - 1; bit >= 0; bit--)
        {
            _bits.Add(((value >> bit) & 1) != 0);
        }

        return this;
    }

    /// <summary>Gives the stream, which ends in the byte holding the stop bit.</summary>
    /// <returns>The stream bytes.</returns>
    internal byte[] ToArray()
    {
        // The stream read backwards is: padding zeros, the stop bit, then the bits in reading order.
        var total = _bits.Count + 1;
        var padding = (ByteBits - (total % ByteBits)) % ByteBits;
        var bytes = new byte[(total + padding) / ByteBits];
        var position = padding;
        SetBit(bytes, position, true);
        foreach (var bit in _bits)
        {
            position++;
            SetBit(bytes, position, bit);
        }

        return bytes;
    }

    /// <summary>Sets a bit counted from the top of the last byte downwards.</summary>
    /// <param name="bytes">The stream.</param>
    /// <param name="position">The number of bits below the top of the last byte.</param>
    /// <param name="value">The bit.</param>
    private static void SetBit(byte[] bytes, int position, bool value)
    {
        if (!value)
        {
            return;
        }

        bytes[bytes.Length - 1 - (position / ByteBits)] |= (byte)(1 << (ByteBits - 1 - (position % ByteBits)));
    }
}
