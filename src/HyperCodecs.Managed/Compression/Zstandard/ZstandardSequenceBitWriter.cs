// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Writes the forward representation of a reversed Zstandard sequence stream.</summary>
/// <param name="destination">The bounded candidate buffer, after the sequence header.</param>
internal ref struct ZstandardSequenceBitWriter(Span<byte> destination)
{
    /// <summary>The bits in one packed byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits emitted by one flush operation.</summary>
    private const int WordBits = sizeof(uint) * ByteBits;

    /// <summary>The storage for the compressed candidate.</summary>
    private readonly Span<byte> _destination = destination;

    /// <summary>The low-order bits waiting to be emitted.</summary>
    private ulong _pending;

    /// <summary>The number of queued bits.</summary>
    private int _count;

    /// <summary>The already flushed byte count.</summary>
    private int _written;

    /// <summary>Gets whether the candidate cannot fit in the supplied buffer.</summary>
    internal bool Overflowed { get; private set; }

    /// <summary>Appends right-aligned bits in least-significant-first order.</summary>
    /// <param name="bits">The value to append.</param>
    /// <param name="count">The exact number of bits to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Write(uint bits, int count)
    {
        _pending |= (ulong)bits << _count;
        _count += count;
        if (_count >= WordBits)
        {
            FlushWord();
        }
    }

    /// <summary>Appends the stop bit and writes the final partial byte.</summary>
    /// <returns>The complete byte count, or zero if the candidate does not fit.</returns>
    internal int Complete()
    {
        Write(1, 1);
        while (!Overflowed && _count > 0)
        {
            if (_written == _destination.Length)
            {
                return 0;
            }

            _destination[_written] = (byte)_pending;
            _written++;
            _pending >>= ByteBits;
            _count -= ByteBits;
        }

        return Overflowed ? 0 : _written;
    }

    /// <summary>Flushes one little-endian word, recording overflow if it cannot fit.</summary>
    private void FlushWord()
    {
        if (_destination.Length - _written < sizeof(uint))
        {
            Overflowed = true;
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_destination[_written..], (uint)_pending);
            _written += sizeof(uint);
        }

        _pending >>= WordBits;
        _count -= WordBits;
    }
}
