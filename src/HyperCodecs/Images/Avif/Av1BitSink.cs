// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Writes AV1 bits most significant first and carries into the arithmetic prefix when needed.</summary>
/// <param name="destination">Scratch space reserved for the complete bit sequence.</param>
internal ref struct Av1BitSink(Span<byte> destination)
{
    /// <summary>The number of bits per byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes holding the emitted prefix.</summary>
    private readonly Span<byte> _destination = destination;

    /// <summary>The number of valid bits in the output prefix.</summary>
    private int _position;

    /// <summary>Gets the number of bytes after zero-padding the final byte.</summary>
    internal readonly int ByteLength => (_position + ByteBits - 1) / ByteBits;

    /// <summary>Appends the low bits of a value in their most-significant-first order.</summary>
    /// <param name="value">The bits to append.</param>
    /// <param name="count">The number of bits to append.</param>
    internal void Write(int value, int count)
    {
        while (count > 0)
        {
            var byteIndex = _position / ByteBits;
            var available = ByteBits - (_position % ByteBits);
            var written = Math.Min(available, count);
            count -= written;
            var previous = available == ByteBits ? 0 : _destination[byteIndex];
            _destination[byteIndex] = (byte)(previous | ((value >> count) << (available - written)));
            _position += written;
        }
    }

    /// <summary>Adds a carry to the existing prefix without changing its length.</summary>
    /// <param name="carry">The amount to add to the prefix's least significant bit.</param>
    internal readonly void Carry(int carry)
    {
        var byteIndex = (_position - 1) / ByteBits;
        carry <<= -_position & (ByteBits - 1);
        while (carry != 0)
        {
            var sum = _destination[byteIndex] + carry;
            _destination[byteIndex] = (byte)sum;
            carry = sum >> ByteBits;
            byteIndex--;
        }
    }
}
