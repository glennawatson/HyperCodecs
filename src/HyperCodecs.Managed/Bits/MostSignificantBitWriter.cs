// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Bits;

/// <summary>Appends right-aligned MSB-first codes and byte-aligns with zero bits.</summary>
/// <param name="destination">Room for the bounded bitstream.</param>
[DebuggerDisplay("MostSignificantBitWriter WrittenCount = {WrittenCount}")]
public ref struct MostSignificantBitWriter(Span<byte> destination)
{
    /// <summary>The number of bits written per destination byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits emitted by one wide store.</summary>
    private const int WordBits = sizeof(uint) * ByteBits;

    /// <summary>The bounded component output buffer.</summary>
    private readonly Span<byte> _destination = destination;

    /// <summary>The most recently appended code bits.</summary>
    private ulong _pending;

    /// <summary>The number of pending, unwritten low bits.</summary>
    private int _pendingCount;

    /// <summary>The number of complete bytes emitted.</summary>
    private int _length;

    /// <summary>Gets the complete bytes written since the last drain, excluding pending bits.</summary>
    public readonly ReadOnlySpan<byte> WrittenSpan => _destination[.._length];

    /// <summary>Gets the complete byte count without taking a view of the buffer.</summary>
    public readonly int WrittenCount => _length;

    /// <summary>Starts overwriting drained bytes without discarding pending bits.</summary>
    public void ResetOutput() => _length = 0;

    /// <summary>Appends one code whose leading zeroes count toward its length.</summary>
    /// <param name="code">The right-aligned bits.</param>
    /// <param name="length">The total number of bits, up to 32 and including zero prefixes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(uint code, int length)
    {
        _pending = (_pending << length) | code;
        _pendingCount += length;
        if (_pendingCount < WordBits)
        {
            return;
        }

        _pendingCount -= WordBits;
        BinaryPrimitives.WriteUInt32BigEndian(_destination[_length..], (uint)(_pending >> _pendingCount));
        _length += sizeof(uint);
    }

    /// <summary>Appends a run of zero bits without shifting by more than one machine word.</summary>
    /// <param name="length">The number of zero bits.</param>
    public void WriteZeros(int length)
    {
        var first = WordBits - _pendingCount;
        if (length < first)
        {
            Write(0, length);
            return;
        }

        // Align the stream before clearing whole bytes.
        Write(0, first);
        length -= first;
        var bytes = length / ByteBits;
        _destination.Slice(_length, bytes).Clear();
        _length += bytes;
        _pending = 0;
        _pendingCount = length % ByteBits;
    }

    /// <summary>Appends whole words in big-endian order without packing individual bits.</summary>
    /// <param name="values">The signed words to append.</param>
    /// <returns>True if the output was byte-aligned and the words were written.</returns>
    public bool TryWriteBigEndianWords(scoped ReadOnlySpan<int> values)
    {
        if ((_pendingCount % ByteBits) != 0)
        {
            return false;
        }

        _ = Complete();
        foreach (var value in values)
        {
            BinaryPrimitives.WriteInt32BigEndian(_destination.Slice(_length, sizeof(int)), value);
            _length += sizeof(int);
        }

        return true;
    }

    /// <summary>Pads any partial byte with zero bits.</summary>
    /// <returns>The coded component length in bytes.</returns>
    public int Complete()
    {
        var remainder = _pendingCount % ByteBits;
        if (remainder != 0)
        {
            Write(0, ByteBits - remainder);
        }

        while (_pendingCount > 0)
        {
            _pendingCount -= ByteBits;
            _destination[_length] = (byte)(_pending >> _pendingCount);
            _length++;
        }

        return _length;
    }
}
