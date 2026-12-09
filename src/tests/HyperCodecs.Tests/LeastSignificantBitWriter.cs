// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes bits starting at the least significant bit of each byte, so a test can build headers and streams a compressor would never emit.</summary>
internal sealed class LeastSignificantBitWriter
{
    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes written so far.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>The bits not yet written as a whole byte.</summary>
    private int _bitBuffer;

    /// <summary>The number of bits in <see cref="_bitBuffer"/>.</summary>
    private int _bitCount;

    /// <summary>Writes a number, its least significant bit first.</summary>
    /// <param name="value">The bits.</param>
    /// <param name="count">The number of bits.</param>
    /// <returns>The writer.</returns>
    internal LeastSignificantBitWriter Bits(int value, int count)
    {
        for (var bit = 0; bit < count; bit++)
        {
            _bitBuffer |= ((value >> bit) & 1) << _bitCount;
            _bitCount++;
            if (_bitCount != ByteBits)
            {
                continue;
            }

            _bytes.Add((byte)_bitBuffer);
            _bitBuffer = 0;
            _bitCount = 0;
        }

        return this;
    }

    /// <summary>Writes a Huffman code, its most significant bit first.</summary>
    /// <param name="code">The code.</param>
    /// <param name="count">The number of bits.</param>
    /// <returns>The writer.</returns>
    internal LeastSignificantBitWriter Code(int code, int count)
    {
        for (var bit = count - 1; bit >= 0; bit--)
        {
            _ = Bits((code >> bit) & 1, 1);
        }

        return this;
    }

    /// <summary>Gives the bytes, padding the last one with zero bits.</summary>
    /// <returns>The deflate bytes.</returns>
    internal byte[] ToArray()
    {
        if (_bitCount > 0)
        {
            _bytes.Add((byte)_bitBuffer);
            _bitBuffer = 0;
            _bitCount = 0;
        }

        return [.. _bytes];
    }
}
