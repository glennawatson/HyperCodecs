// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads the forward little-endian MagSgn and SigProp streams in T.814 7.1.2 and 7.1.5.</summary>
/// <param name="source">The bounded byte segment.</param>
/// <param name="magnitude">Whether the segment ends with one synthetic all-ones byte instead of unlimited zeros.</param>
internal ref struct Jpeg2000HighThroughputForwardBits(ReadOnlySpan<byte> source, bool magnitude)
{
    /// <summary>The maximum bits in an unstuffed byte.</summary>
    private const int ByteBits = Jpeg2000SamplePrecision.ByteBits;

    /// <summary>The width of the byte after a full 0xFF.</summary>
    private const int StuffedBits = ByteBits - 1;

    /// <summary>The available real bytes.</summary>
    private ReadOnlySpan<byte> _source = source;

    /// <summary>The queued bits in decoding order, starting at the least significant end.</summary>
    private uint _window;

    /// <summary>The number of bits in the window.</summary>
    private int _stored;

    /// <summary>The width of the next real or synthetic byte.</summary>
    private int _width = ByteBits;

    /// <summary>Whether the one synthetic MagSgn byte is spent.</summary>
    private bool _terminated;

    /// <summary>Reads one symbol or a fixed number of magnitude bits.</summary>
    /// <param name="count">The number of bits to read.</param>
    /// <returns>The first bit as the least significant bit of the value.</returns>
    internal uint Read(int count)
    {
        while (_stored < count)
        {
            var next = ReadByte();
            _window |= (uint)next << _stored;
            _stored += _width;
            _width = next == byte.MaxValue ? StuffedBits : ByteBits;
        }

        var result = _window & ((1U << count) - 1);
        _window >>= count;
        _stored -= count;
        return result;
    }

    /// <summary>Imports a bounded byte or applies the stream-specific termination rule.</summary>
    /// <returns>The byte with any stuffed bit cleared.</returns>
    /// <exception cref="InvalidDataException">The stream has an invalid stuffed bit or consumes more than one appended magnitude byte.</exception>
    private int ReadByte()
    {
        if (_source.IsEmpty)
        {
            if (!magnitude)
            {
                return 0;
            }

            if (_terminated)
            {
                throw new InvalidDataException("Truncated JPEG 2000 HT magnitude and sign stream.");
            }

            _terminated = true;
            return (1 << _width) - 1;
        }

        var value = _source[0];
        _source = _source[1..];
        return value >> _width == 0 ? value : throw new InvalidDataException("Invalid JPEG 2000 HT forward stuffing bit.");
    }
}
