// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes JPEG XL fields least significant bit first, for building test codestreams.</summary>
public sealed class JpegXlTestBits
{
    /// <summary>The bit width of one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits written so far, in stream order.</summary>
    private readonly List<bool> _bits = [];

    /// <summary>Writes the low bits of a value, lowest first.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">The number of bits.</param>
    internal void Write(uint value, int count)
    {
        for (var index = 0; index < count; index++)
        {
            _bits.Add(((value >> index) & 1) != 0);
        }
    }

    /// <summary>Writes a prefix code of the given width, most significant bit first.</summary>
    /// <param name="code">The code.</param>
    /// <param name="width">The width in bits.</param>
    internal void WriteCode(uint code, int width)
    {
        for (var index = width - 1; index >= 0; index--)
        {
            Write((code >> index) & 1, 1);
        }
    }

    /// <summary>Pads with zero bits to the next byte boundary.</summary>
    internal void Align() => Write(0, (ByteBits - (_bits.Count % ByteBits)) % ByteBits);

    /// <summary>Gets the bytes written, which must be aligned.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] ToArray()
    {
        var bytes = new byte[_bits.Count / ByteBits];
        for (var index = 0; index < _bits.Count; index++)
        {
            bytes[index / ByteBits] |= (byte)(Convert.ToInt32(_bits[index]) << (index % ByteBits));
        }

        return bytes;
    }
}
