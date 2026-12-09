// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads the reverse variable length code and MagRef streams in T.814 7.1.4 and 7.1.6.</summary>
internal ref struct Jpeg2000HighThroughputBackwardBits
{
    /// <summary>The low bits retained when the high bit is stuffed.</summary>
    private const int SevenBits = 0x7F;

    /// <summary>The low three bits in the partial variable length code byte.</summary>
    private const int ThreeBits = 0x07;

    /// <summary>The high nibble contains the initial variable length code bits.</summary>
    private const int Nibble = 4;

    /// <summary>A subsequent 0x7F-valued payload is stuffed after a byte above this threshold.</summary>
    private const int StuffAfter = 0x8F;

    /// <summary>Whether to synthesize zero bits after the final real byte.</summary>
    private readonly bool _refinement;

    /// <summary>The unconsumed real bytes in physical storage order.</summary>
    private ReadOnlySpan<byte> _source;

    /// <summary>The unconsumed bits, starting at the least significant end.</summary>
    private uint _window;

    /// <summary>The number of queued bits.</summary>
    private int _stored;

    /// <summary>Whether the last imported byte enables stuffing on the next byte.</summary>
    private bool _stuff;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000HighThroughputBackwardBits"/> struct.</summary>
    /// <param name="source">The bounded variable length code suffix or MagRef segment.</param>
    /// <param name="refinement">True for MagRef, false for variable length code.</param>
    internal Jpeg2000HighThroughputBackwardBits(ReadOnlySpan<byte> source, bool refinement)
    {
        _refinement = refinement;
        if (refinement)
        {
            _source = source;
            _stuff = true;
            return;
        }

        var packed = source[^sizeof(ushort)];
        var initial = packed >> Nibble;
        _stored = (initial & ThreeBits) == ThreeBits ? Nibble - 1 : Nibble;
        _window = (uint)initial & ((1U << _stored) - 1);
        _stuff = (packed | Jpeg2000HighThroughputQuadCodes.QuadMask) > StuffAfter;
        _source = source[..^sizeof(ushort)];
    }

    /// <summary>Peeks at a prefix without requiring unused lookahead bits to be present.</summary>
    /// <param name="count">The maximum number of bits needed to identify a codeword.</param>
    /// <returns>The next bits, zero-extended for lookup only.</returns>
    internal uint Peek(int count)
    {
        while (_stored < count && !_source.IsEmpty)
        {
            var value = _source[^1];
            _source = _source[..^1];
            var stuffed = _stuff && (value & SevenBits) == SevenBits;
            _window |= (uint)(stuffed ? SevenBits : value) << _stored;
            _stored += stuffed ? Jpeg2000SamplePrecision.ByteBits - 1 : Jpeg2000SamplePrecision.ByteBits;
            _stuff = value > StuffAfter;
        }

        return _window & ((1U << count) - 1);
    }

    /// <summary>Reads an exact number of bits rather than only looking at a prefix.</summary>
    /// <param name="count">The number of bits consumed by the code.</param>
    /// <returns>The unsigned decoded bits.</returns>
    internal uint Read(int count)
    {
        var value = Peek(count);
        Advance(count);
        return value;
    }

    /// <summary>Consumes the actual length of the codeword.</summary>
    /// <param name="count">The decoded codeword length.</param>
    /// <exception cref="InvalidDataException">A variable length code codeword exceeds its available real bits.</exception>
    internal void Advance(int count)
    {
        if (count > _stored && !_refinement)
        {
            throw new InvalidDataException("Truncated JPEG 2000 HT variable-length codeword.");
        }

        _window >>= count;
        _stored = Math.Max(0, _stored - count);
    }
}
