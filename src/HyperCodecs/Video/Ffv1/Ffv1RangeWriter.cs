// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Inverts the binary and scalar decoding rules in RFC 9043 sections 3.8.1.1 and 3.8.1.2.</summary>
internal ref struct Ffv1RangeWriter
{
    /// <summary>The next-byte radix and normalisation threshold.</summary>
    private const uint Radix = Ffv1RangeStates.StateCount;

    /// <summary>The number of bits shifted during a normalisation.</summary>
    private const int ByteBits = 8;

    /// <summary>The context slots of the exponent, sign and mantissa fields.</summary>
    private const int SignContext = 11;

    /// <summary>The first mantissa context slot.</summary>
    private const int MantissaContext = 22;

    /// <summary>The exponent used when sharing binary contexts for large exponents.</summary>
    private const int LastExponent = 9;

    /// <summary>The exponent used when sharing sign contexts for large exponents.</summary>
    private const int LastSignExponent = LastExponent + 1;

    /// <summary>The range assigned before any binary symbols.</summary>
    private const uint InitialRange = 0xFF00;

    /// <summary>The final output writer.</summary>
    private readonly IBufferWriter<byte> _destination;

    /// <summary>The fixed-size staging buffer for resolved bytes.</summary>
    private readonly Span<byte> _buffer;

    /// <summary>The first code point in the current arithmetic interval.</summary>
    private uint _lower;

    /// <summary>The number of code points in the arithmetic interval.</summary>
    private uint _range;

    /// <summary>The most recent unresolved byte before any consecutive FF bytes.</summary>
    private int _pendingByte;

    /// <summary>The consecutive FF bytes that a carry may turn into zeros.</summary>
    private int _pendingCount;

    /// <summary>The resolved byte count in the staging buffer.</summary>
    private int _buffered;

    /// <summary>Initializes a new instance of the <see cref="Ffv1RangeWriter"/> struct.</summary>
    /// <param name="destination">The writer receiving resolved bytes.</param>
    /// <param name="buffer">Nonempty scratch space for batched writes.</param>
    internal Ffv1RangeWriter(IBufferWriter<byte> destination, Span<byte> buffer)
    {
        _destination = destination;
        _buffer = buffer;
        _lower = 0;
        _range = InitialRange;
        _pendingByte = -1;
    }

    /// <summary>Gets the emitted byte count after flushing the buffered bytes.</summary>
    internal int WrittenCount { get; private set; }

    /// <summary>Gets the uncomplemented CRC of the flushed arithmetic bytes.</summary>
    internal uint Parity { get; private set; }

    /// <summary>Encodes one binary decision and advances its probability state.</summary>
    /// <param name="state">The selected probability state.</param>
    /// <param name="symbol">The binary decision.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteBit(scoped ref byte state, bool symbol)
    {
        var upperRange = (_range * state) >> ByteBits;
        var lowerRange = _range - upperRange;
        if (symbol)
        {
            _lower += lowerRange;
            _range = upperRange;
            state = Ffv1RangeStates.AfterOne[state];
        }
        else
        {
            _range = lowerRange;
            state = (byte)(Radix - Ffv1RangeStates.AfterOne[(int)Radix - state]);
        }

        if (_range >= Radix)
        {
            return;
        }

        ShiftLower();
        _range <<= ByteBits;
    }

    /// <summary>Encodes one unsigned or signed scalar using the selected group of binary states.</summary>
    /// <param name="states">The 32 probability states for this integer class.</param>
    /// <param name="value">The signed or unsigned integer.</param>
    /// <param name="signed">True to write a sign after a nonzero magnitude.</param>
    internal void WriteInteger(scoped Span<byte> states, int value, bool signed)
    {
        ref var first = ref states[0];
        WriteBit(ref first, value == 0);
        if (value == 0)
        {
            return;
        }

        var magnitude = (uint)Math.Abs(value);
        var exponent = BitOperations.Log2(magnitude);
        WriteMagnitude(ref first, magnitude, exponent);
        if (signed)
        {
            WriteBit(ref Unsafe.Add(ref first, SignContext + Math.Min(exponent, LastSignExponent)), value < 0);
        }
    }

    /// <summary>Terminates the arithmetic block in Closed mode.</summary>
    internal void Finish()
    {
        // Prefer an interior code ending in implied zero bytes, without extending the block.
        var aligned = (_lower + byte.MaxValue) & ~((uint)byte.MaxValue);
        if (aligned < _lower + _range)
        {
            _lower = aligned;
        }

        // The lower bound is aligned to a byte above, so one shift leaves nothing behind.
        ShiftLower();
        ResolvePending(0);
        FlushBuffer();
    }

    /// <summary>Emits the unary exponent followed by the lower magnitude bits.</summary>
    /// <param name="states">The first of the 32 states in the selected group.</param>
    /// <param name="magnitude">The nonzero absolute value.</param>
    /// <param name="exponent">The position of the highest set bit.</param>
    private void WriteMagnitude(scoped ref byte states, uint magnitude, int exponent)
    {
        for (var prefix = 0; prefix < exponent; prefix++)
        {
            WriteBit(ref Unsafe.Add(ref states, 1 + Math.Min(prefix, LastExponent)), true);
        }

        WriteBit(ref Unsafe.Add(ref states, 1 + Math.Min(exponent, LastExponent)), false);
        for (var bit = exponent - 1; bit >= 0; bit--)
        {
            WriteBit(ref Unsafe.Add(ref states, MantissaContext + Math.Min(bit, LastExponent)), ((magnitude >> bit) & 1) != 0);
        }
    }

    /// <summary>Shifts out the high byte without committing bytes a later carry could modify.</summary>
    private void ShiftLower()
    {
        var high = _lower >> ByteBits;
        _lower = (_lower & byte.MaxValue) << ByteBits;
        if (high == byte.MaxValue)
        {
            _pendingCount++;
            return;
        }

        ResolvePending((int)(high >> ByteBits));
        _pendingByte = (byte)high;
    }

    /// <summary>Applies a resolved carry to the preceding byte and any following FF bytes.</summary>
    /// <param name="carry">Zero or one carried into the pending prefix.</param>
    private void ResolvePending(int carry)
    {
        if (_pendingByte >= 0)
        {
            AppendByte((byte)(_pendingByte + carry));
        }

        var repeated = (byte)(byte.MaxValue + carry);
        while (_pendingCount > 0)
        {
            var count = Math.Min(_pendingCount, _buffer.Length - _buffered);
            _buffer.Slice(_buffered, count).Fill(repeated);
            _buffered += count;
            _pendingCount -= count;
            FlushIfFull();
        }
    }

    /// <summary>Stages a resolved byte for a batched destination write.</summary>
    /// <param name="value">The arithmetic byte no longer affected by carry.</param>
    private void AppendByte(byte value)
    {
        _buffer[_buffered] = value;
        _buffered++;
        FlushIfFull();
    }

    /// <summary>Flushes a complete staging buffer.</summary>
    private void FlushIfFull()
    {
        if (_buffered == _buffer.Length)
        {
            FlushBuffer();
        }
    }

    /// <summary>Writes the staged prefix and updates its length and checksum.</summary>
    private void FlushBuffer()
    {
        if (_buffered == 0)
        {
            return;
        }

        var staged = _buffer[.._buffered];
        Parity = Ffv1Parity.Append(staged, Parity);
        _destination.Write(staged);
        WrittenCount += _buffered;
        _buffered = 0;
    }
}
