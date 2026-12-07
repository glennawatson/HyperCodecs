// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Reads a Zstandard entropy stream backward from its final one bit.</summary>
internal ref struct ZstandardReverseBits
{
    /// <summary>The number of bits per byte of the entropy stream.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits to append to the window on a wide refill.</summary>
    private const int WordBits = sizeof(uint) * ByteBits;

    /// <summary>The encoded stream, including its final marker.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>The start of the bytes already loaded into the window.</summary>
    private int _offset;

    /// <summary>The pending bits in the low end of the window, with the next bit at the top of the pending range.</summary>
    private ulong _window;

    /// <summary>The number of available bits in the window.</summary>
    private int _available;

    /// <summary>Initializes a new instance of the <see cref="ZstandardReverseBits"/> struct.</summary>
    /// <param name="data">The complete compressed stream.</param>
    /// <exception cref="InvalidDataException">The final byte does not contain a stop bit.</exception>
    internal ZstandardReverseBits(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || data[^1] == 0)
        {
            throw new InvalidDataException("A Zstandard entropy stream has no stop bit.");
        }

        _data = data;
        _offset = data.Length - 1;
        _available = BitOperations.Log2(data[^1]);
        _window = data[^1];
    }

    /// <summary>Gets the number of unread bits before the start of the stream.</summary>
    internal readonly int RemainingBits => (_offset * ByteBits) + _available;

    /// <summary>Consumes up to 32 bits with the first bit in the highest position.</summary>
    /// <param name="count">The number of bits to consume.</param>
    /// <returns>The next bits, right aligned.</returns>
    /// <exception cref="InvalidDataException">The stream cannot supply the requested bits.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint Read(int count)
    {
        if (count > RemainingBits)
        {
            throw new InvalidDataException("A Zstandard entropy stream ends inside a code.");
        }

        var value = PeekAvailable(count);
        _available -= count;
        return value;
    }

    /// <summary>Looks ahead across a maximum-width prefix code, padding missing low bits with zero.</summary>
    /// <param name="count">The lookup table's prefix width.</param>
    /// <returns>The next prefix, without consuming it.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PeekPadded(int count)
    {
        var available = Math.Min(count, RemainingBits);
        return (int)(PeekAvailable(available) << (count - available));
    }

    /// <summary>Consumes a previously looked-up Huffman code.</summary>
    /// <param name="count">The exact bit width of the code.</param>
    /// <exception cref="InvalidDataException">The code cannot fit in the loaded part of the stream.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SkipCode(int count)
    {
        if (count <= 0 || count > _available)
        {
            throw new InvalidDataException("Invalid Zstandard Huffman code.");
        }

        _available -= count;
    }

    /// <summary>Returns a right-aligned prefix whose bits are known to exist.</summary>
    /// <param name="count">The number of bits to return.</param>
    /// <returns>The next bits, without consuming them.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint PeekAvailable(int count)
    {
        if (count > _available)
        {
            Refill(count);
        }

        return (uint)((_window >> (_available - count)) & ((1UL << count) - 1));
    }

    /// <summary>Loads earlier bytes below the unused part of the current window.</summary>
    /// <param name="minimum">The number of existing source bits needed in the window.</param>
    private void Refill(int minimum)
    {
        if (_offset >= sizeof(uint))
        {
            _offset -= sizeof(uint);
            _window = (_window << WordBits) | BinaryPrimitives.ReadUInt32LittleEndian(_data[_offset..]);
            _available += WordBits;
            return;
        }

        while (_available < minimum)
        {
            _offset--;
            _window = (_window << ByteBits) | _data[_offset];
            _available += ByteBits;
        }
    }
}
