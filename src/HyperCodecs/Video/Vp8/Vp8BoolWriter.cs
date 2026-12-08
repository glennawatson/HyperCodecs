// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Vp8;

/// <summary>Writes an RFC 6386 §7 boolean partition to a fixed span or a forward-only writer.</summary>
internal ref struct Vp8BoolWriter
{
    /// <summary>The probability exponent and coded byte width.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of leading zeroes in a normalized interval.</summary>
    private const int NormalizedLeadingZeros = (sizeof(int) * ByteBits) - ByteBits;

    /// <summary>The probability of an equiprobable zero.</summary>
    private const int Half = 128;

    /// <summary>The largest requested span for streamed output.</summary>
    private const int ChunkSize = 4096;

    /// <summary>The bytes to which the partition is appended, or null for a fixed span.</summary>
    private readonly IBufferWriter<byte>? _destination;

    /// <summary>The writable bytes not yet committed.</summary>
    private Span<byte> _output;

    /// <summary>The number of populated bytes in the active output span.</summary>
    private int _used;

    /// <summary>The lower end of the interval since the last normalized byte.</summary>
    private int _low;

    /// <summary>The current normalized width of the interval.</summary>
    private int _range = byte.MaxValue;

    /// <summary>The number of normalization shifts since the last byte.</summary>
    private int _shifted;

    /// <summary>The most recent byte that can still receive a carry.</summary>
    private int _pending = -1;

    /// <summary>The count of pending all-one bytes that may receive a carry.</summary>
    private int _trailingOnes;

    /// <summary>Initializes a new instance of the <see cref="Vp8BoolWriter"/> struct for a bounded partition.</summary>
    /// <param name="output">The contiguous capacity available for the partition.</param>
    internal Vp8BoolWriter(Span<byte> output) => _output = output;

    /// <summary>Initializes a new instance of the <see cref="Vp8BoolWriter"/> struct for append-only output.</summary>
    /// <param name="destination">The writer that receives the completed bytes.</param>
    internal Vp8BoolWriter(IBufferWriter<byte> destination) => _destination = destination;

    /// <summary>Writes a boolean at the specified probability of zero.</summary>
    /// <param name="one">Whether the written bit is set.</param>
    /// <param name="probability">The probability of zero scaled by 256.</param>
    internal void Write(bool one, int probability)
    {
        var split = 1 + (((_range - 1) * probability) >> ByteBits);
        var range = one ? _range - split : split;
        _low += one ? split : 0;

        var shift = BitOperations.LeadingZeroCount((uint)range) - NormalizedLeadingZeros;
        _range = range << shift;
        var total = _shifted + shift;
        if (total < ByteBits)
        {
            _low <<= shift;
            _shifted = total;
            return;
        }

        var next = _low << (ByteBits - _shifted);
        Queue(next >> ByteBits);
        _shifted = total - ByteBits;
        _low = (next & byte.MaxValue) << _shifted;
    }

    /// <summary>Writes an equiprobable bit.</summary>
    /// <param name="one">Whether the written bit is set.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Flag(bool one) => Write(one, Half);

    /// <summary>Writes an unsigned field in most-significant bit order.</summary>
    /// <param name="value">The bits to write.</param>
    /// <param name="bits">The width of the field.</param>
    internal void Literal(int value, int bits)
    {
        for (var index = bits - 1; index >= 0; index--)
        {
            Flag(((value >> index) & 1) != 0);
        }
    }

    /// <summary>Finishes the partition and provides zero lookahead for the decoder.</summary>
    /// <returns>The bytes written when using the fixed-span constructor, or zero for streamed output.</returns>
    internal int Finish()
    {
        // Appending the lower endpoint and padding with zeroes preserves the final interval.
        var tail = _low << (ByteBits - _shifted);
        Queue(tail >> ByteBits);
        Queue(tail & byte.MaxValue);
        Queue(0);
        Queue(0);
        FlushPending(carry: false);
        if (_destination is null)
        {
            return _used;
        }

        _destination.Advance(_used);
        return 0;
    }

    /// <summary>Delays the last byte and any trailing ones until a carry is resolved.</summary>
    /// <param name="value">The next byte, possibly with a carry into the pending prefix.</param>
    private void Queue(int value)
    {
        if (value == byte.MaxValue)
        {
            _trailingOnes++;
            return;
        }

        FlushPending(value > byte.MaxValue);
        _pending = value & byte.MaxValue;
    }

    /// <summary>Commits a prefix that can no longer change.</summary>
    /// <param name="carry">Whether to increment the prefix.</param>
    private void FlushPending(bool carry)
    {
        if (_pending >= 0)
        {
            WriteByte((byte)(_pending + (carry ? 1 : 0)));
        }

        var fill = carry ? (byte)0 : byte.MaxValue;
        while (_trailingOnes > 0)
        {
            WriteByte(fill);
            _trailingOnes--;
        }
    }

    /// <summary>Appends a finalized byte and renews streamed capacity as needed.</summary>
    /// <param name="value">The finalized output byte.</param>
    /// <exception cref="ArgumentOutOfRangeException">The fixed partition exceeds its available space.</exception>
    private void WriteByte(byte value)
    {
        if (_used == _output.Length)
        {
            RenewOutput();
        }

        _output[_used] = value;
        _used++;
    }

    /// <summary>Commits the active span and obtains streamed output space.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The fixed partition exceeds its available space.</exception>
    private void RenewOutput()
    {
        if (_destination is null)
        {
            // This runs only when the fixed span is full, so the partition does not fit.
            throw new ArgumentOutOfRangeException(nameof(_used), _used, "The VP8 partition exceeds its fixed capacity.");
        }

        if (_used != 0)
        {
            _destination.Advance(_used);
        }

        _output = _destination.GetSpan(ChunkSize)[..ChunkSize];
        _used = 0;
    }
}
