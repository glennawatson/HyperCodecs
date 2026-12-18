// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Webp;

/// <summary>Reads least-significant-bit-first fields from a VP8L bitstream.</summary>
internal ref struct WebpBits
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of bits loaded by a four-byte refill.</summary>
    private const int RefillBits = 32;

    /// <summary>Bytes that have not been loaded into the bit reservoir.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>The unread bits in least-significant-bit-first order.</summary>
    private ulong _reservoir;

    /// <summary>The number of unread bits in the reservoir.</summary>
    private int _available;

    /// <summary>Initializes a new instance of the <see cref="WebpBits"/> struct.</summary>
    /// <param name="data">The compressed payload.</param>
    internal WebpBits(ReadOnlySpan<byte> data) => _remaining = data;

    /// <summary>Reads an unsigned field.</summary>
    /// <param name="count">The number of bits in the field.</param>
    /// <returns>The field value.</returns>
    internal int Read(int count)
    {
        if (_available < count)
        {
            Refill(count);
        }

        var value = (int)(_reservoir & ((1UL << count) - 1));
        _reservoir >>= count;
        _available -= count;
        return value;
    }

    /// <summary>Refills the bit reservoir, rejecting an incomplete field.</summary>
    /// <param name="count">The number of bits needed.</param>
    /// <exception cref="InvalidDataException">The stream ends before the requested bits.</exception>
    private void Refill(int count)
    {
        if (_remaining.Length >= sizeof(uint))
        {
            _reservoir |= (ulong)BinaryPrimitives.ReadUInt32LittleEndian(_remaining) << _available;
            _available += RefillBits;
            _remaining = _remaining[sizeof(uint)..];
            return;
        }

        while (_available < count)
        {
            if (_remaining.IsEmpty)
            {
                throw new InvalidDataException("Truncated WebP lossless bitstream.");
            }

            _reservoir |= (ulong)_remaining[0] << _available;
            _available += ByteBits;
            _remaining = _remaining[1..];
        }
    }
}
