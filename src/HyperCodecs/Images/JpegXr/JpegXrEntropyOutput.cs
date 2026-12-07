// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>Writes one tile's variable-length fields in most-significant-bit order.</summary>
internal ref struct JpegXrEntropyOutput
{
    /// <summary>The number of bits per output byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The tile buffer reserved by the caller.</summary>
    private readonly Span<byte> _destination;

    /// <summary>The next complete byte to write.</summary>
    private int _position;

    /// <summary>The unused low bits of the last incomplete byte.</summary>
    private uint _pending;

    /// <summary>The number of pending bits, less than a byte between writes.</summary>
    private int _pendingBits;

    /// <summary>Initializes a new instance of the <see cref="JpegXrEntropyOutput"/> struct.</summary>
    /// <param name="destination">The span reserved for the tile's entropy payload.</param>
    internal JpegXrEntropyOutput(Span<byte> destination) => _destination = destination;

    /// <summary>Appends a field of up to 15 bits without inserting byte-stuffing markers.</summary>
    /// <param name="value">The right-aligned bits, with higher bits clear.</param>
    /// <param name="width">The number of bits to append.</param>
    internal void Write(uint value, int width)
    {
        _pending = (_pending << width) | value;
        _pendingBits += width;
        while (_pendingBits >= ByteBits)
        {
            _pendingBits -= ByteBits;
            _destination[_position] = (byte)(_pending >> _pendingBits);
            _position++;
        }

        _pending &= (1U << _pendingBits) - 1;
    }

    /// <summary>Pads the tile's final byte with zeros and returns the exact payload size.</summary>
    /// <returns>The number of payload bytes to commit.</returns>
    internal int Finish()
    {
        Write(0, -_pendingBits & (ByteBits - 1));
        return _position;
    }
}
