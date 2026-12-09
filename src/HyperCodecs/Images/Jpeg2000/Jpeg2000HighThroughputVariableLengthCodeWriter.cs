// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Packs the variable length code bit-stream forwards; the cleanup segment stores it reversed (T.814 F.4).</summary>
/// <remarks>Bits gather in a 64-bit accumulator; each byte leaving it applies the stuffing rule of emitVLCBits.</remarks>
internal ref struct Jpeg2000HighThroughputVariableLengthCodeWriter
{
    /// <summary>The bits in a complete byte.</summary>
    private const int FullByte = 8;

    /// <summary>The bits in a byte that carries a stuffed zero.</summary>
    private const int StuffedByte = 7;

    /// <summary>The low nibble of the final segment byte holds Scup, so packing starts four bits in.</summary>
    private const int ReservedBits = 4;

    /// <summary>A byte above this value forbids a following 0x7F pattern once reversed.</summary>
    private const int MarkerLimit = 0x8F;

    /// <summary>The seven-bit pattern that needs a stuffed zero after a large byte.</summary>
    private const int StuffedPattern = 0x7F;

    /// <summary>The accumulator level at which complete bytes are drained.</summary>
    private const int DrainBits = 32;

    /// <summary>The variable length code bytes in emission order.</summary>
    private readonly Span<byte> _target;

    /// <summary>The pending bits, first bit in the least significant position.</summary>
    private ulong _pending;

    /// <summary>The number of pending bits.</summary>
    private int _bits;

    /// <summary>The last complete byte.</summary>
    private int _last;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000HighThroughputVariableLengthCodeWriter"/> struct (initVLCPacker).</summary>
    /// <param name="target">The output space.</param>
    internal Jpeg2000HighThroughputVariableLengthCodeWriter(Span<byte> target)
    {
        _target = target;
        target[0] = byte.MaxValue;
        Length = 1;
        _last = byte.MaxValue;
        _pending = (1 << ReservedBits) - 1;
        _bits = ReservedBits;
    }

    /// <summary>Gets the number of complete bytes.</summary>
    internal int Length { get; private set; }

    /// <summary>Gets the partial byte for termination, valid after <see cref="Finish"/>.</summary>
    internal readonly int Pending => (int)_pending;

    /// <summary>Gets the mask of occupied bits in <see cref="Pending"/>, valid after <see cref="Finish"/>.</summary>
    internal readonly int PendingMask => byte.MaxValue >> (FullByte - _bits);

    /// <summary>Emits a little-endian codeword (emitVLCBits).</summary>
    /// <param name="codeword">The codeword, first bit in the least significant position, with no bits above <paramref name="count"/>.</param>
    /// <param name="count">The number of bits, at most 31.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(int codeword, int count)
    {
        _pending |= (ulong)(uint)codeword << _bits;
        _bits += count;
        if (_bits >= DrainBits)
        {
            Drain();
        }
    }

    /// <summary>Drains complete bytes, including a final stuffed byte, leaving fewer than eight bits pending.</summary>
    internal void Finish()
    {
        Drain();

        // emitVLCBits completes a byte at its seventh bit when that bit pattern needs a stuffed zero.
        if (_bits == StuffedByte && _last > MarkerLimit && ((int)_pending & StuffedPattern) == StuffedPattern)
        {
            Emit(StuffedByte);
        }
    }

    /// <summary>Stores the partial byte when it cannot share the adaptive run length stream's final byte.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Append() => Store((int)_pending);

    /// <summary>Moves every complete byte to the stream.</summary>
    private void Drain()
    {
        while (_bits >= FullByte)
        {
            var stuffed = _last > MarkerLimit && ((int)_pending & StuffedPattern) == StuffedPattern;
            Emit(stuffed ? StuffedByte : FullByte);
        }
    }

    /// <summary>Emits the low bits of the accumulator as one byte.</summary>
    /// <param name="width">Seven when the byte carries a stuffed zero, otherwise eight.</param>
    private void Emit(int width)
    {
        var value = (int)_pending & ((1 << width) - 1);
        _pending >>= width;
        _bits -= width;
        Store(value);
        _last = value;
    }

    /// <summary>Appends one byte.</summary>
    /// <param name="value">The byte value.</param>
    private void Store(int value)
    {
        _target[Length] = (byte)value;
        Length++;
    }
}
