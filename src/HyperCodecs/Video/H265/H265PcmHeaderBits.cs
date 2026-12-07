// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.H265;

/// <summary>Writes the fixed and Exp-Golomb fields of HEVC parameter sets and slice headers.</summary>
/// <param name="destination">Scratch for the raw parameter-set or slice header.</param>
internal ref struct H265PcmHeaderBits(Span<byte> destination)
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The scratch for the raw header bytes.</summary>
    private readonly Span<byte> _destination = destination;

    /// <summary>The pending most-significant-first bits.</summary>
    private uint _pending;

    /// <summary>The number of bits in the pending byte.</summary>
    private int _count;

    /// <summary>The number of full bytes in the destination.</summary>
    private int _length;

    /// <summary>Gets the complete byte-aligned prefix.</summary>
    internal readonly ReadOnlySpan<byte> Written => _destination[.._length];

    /// <summary>Writes the low bits of a fixed-width field, high bit first.</summary>
    /// <param name="value">The bits to write.</param>
    /// <param name="width">The width of the field in bits.</param>
    internal void Fixed(uint value, int width)
    {
        for (var bit = width - 1; bit >= 0; bit--)
        {
            _pending = (_pending << 1) | ((value >> bit) & 1);
            _count++;
            if (_count != ByteBits)
            {
                continue;
            }

            _destination[_length] = (byte)_pending;
            _length++;
            _pending = 0;
            _count = 0;
        }
    }

    /// <summary>Writes a clause 9.2 unsigned Exp-Golomb field.</summary>
    /// <param name="value">The value, nonnegative.</param>
    internal void Unsigned(int value)
    {
        var code = (uint)value + 1;
        var prefix = BitOperations.Log2(code);
        Fixed(0, prefix);
        Fixed(code, prefix + 1);
    }

    /// <summary>Appends the one bit and zero padding of a trailing or alignment field.</summary>
    internal void StopAndAlign()
    {
        Fixed(1, 1);
        Fixed(0, (ByteBits - _count) % ByteBits);
    }
}
