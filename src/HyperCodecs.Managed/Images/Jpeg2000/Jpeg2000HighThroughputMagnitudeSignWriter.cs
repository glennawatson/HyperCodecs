// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Packs the forward MagSgn bit-stream with the bit stuffing of T.814 F.4.</summary>
/// <remarks>Bits gather in a 64-bit accumulator and leave a byte at a time, so stuffing is decided per byte rather than per bit.</remarks>
internal ref struct Jpeg2000HighThroughputMagnitudeSignWriter
{
    /// <summary>The bits that fit in a byte following anything other than 0xFF.</summary>
    private const int FullByte = 8;

    /// <summary>The bits that fit in a byte following 0xFF.</summary>
    private const int StuffedByte = 7;

    /// <summary>The accumulator level at which complete bytes are drained.</summary>
    private const int DrainBits = 32;

    /// <summary>The byte-stream, which starts the cleanup segment.</summary>
    private readonly Span<byte> _target;

    /// <summary>The pending bits, first bit in the least significant position.</summary>
    private ulong _pending;

    /// <summary>The number of pending bits.</summary>
    private int _bits;

    /// <summary>The capacity of the next byte.</summary>
    private int _capacity;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000HighThroughputMagnitudeSignWriter"/> struct.</summary>
    /// <param name="target">The output space.</param>
    internal Jpeg2000HighThroughputMagnitudeSignWriter(Span<byte> target)
    {
        _target = target;
        _capacity = FullByte;
    }

    /// <summary>Gets the number of complete bytes.</summary>
    internal int Length { get; private set; }

    /// <summary>Emits the low bits of a MagSgn value, least significant first.</summary>
    /// <param name="value">The value whose low bits are emitted; higher bits are ignored.</param>
    /// <param name="count">The number of bits, at most 31.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(uint value, int count)
    {
        _pending |= (value & ((1UL << count) - 1)) << _bits;
        _bits += count;
        if (_bits >= DrainBits)
        {
            Drain();
        }
    }

    /// <summary>Emits the low bits of a MagSgn value that may be wider than 31 bits.</summary>
    /// <param name="value">The value whose low bits are emitted; higher bits are ignored.</param>
    /// <param name="count">The number of bits, at most 62.</param>
    internal void WriteWide(ulong value, int count)
    {
        // The accumulator holds fewer than 32 bits between writes, so the field goes in two halves of at most 31 bits.
        const int Half = DrainBits - 1;
        var low = Math.Min(count, Half);
        Write((uint)value, low);
        if (count > low)
        {
            Write((uint)(value >> low), count - low);
        }
    }

    /// <summary>Pads with ones and drops a final 0xFF that the decoder can infer (termMSPacker).</summary>
    internal void Finish()
    {
        Drain();
        if (_bits > 0)
        {
            var last = (int)_pending | (((1 << (_capacity - _bits)) - 1) << _bits);
            if (last != byte.MaxValue)
            {
                Store(last);
            }

            return;
        }

        if (_capacity == StuffedByte)
        {
            Length--;
        }
    }

    /// <summary>Moves every complete byte to the stream, reducing the byte after 0xFF to seven bits.</summary>
    private void Drain()
    {
        while (_bits >= _capacity)
        {
            var value = (int)_pending & ((1 << _capacity) - 1);
            _pending >>= _capacity;
            _bits -= _capacity;
            Store(value);
            _capacity = value == byte.MaxValue ? StuffedByte : FullByte;
        }
    }

    /// <summary>Appends one byte.</summary>
    /// <param name="value">The byte value.</param>
    private void Store(int value)
    {
        _target[Length] = (byte)value;
        Length++;
    }
}
