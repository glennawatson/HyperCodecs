// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Reads the RFC 9043 range-coding model for the writer's round-trip tests.</summary>
internal ref struct Ffv1TestRangeReader
{
    /// <summary>The number of bits shifted per incoming octet.</summary>
    private const int ByteBits = 8;

    /// <summary>Where high exponents start to share one binary context.</summary>
    private const int LastExponent = 9;

    /// <summary>The first sign context index in Figure 21.</summary>
    private const int SignContext = 11;

    /// <summary>The first mantissa context index in Figure 21.</summary>
    private const int MantissaContext = 22;

    /// <summary>The input bytes up to but not including CRC or slice length fields.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The next byte to load into the sliding arithmetic window.</summary>
    private int _position;

    /// <summary>The window's current interval width.</summary>
    private int _range;

    /// <summary>The coded value's offset within the window.</summary>
    private int _code;

    /// <summary>Initializes a new instance of the <see cref="Ffv1TestRangeReader"/> struct.</summary>
    /// <param name="source">One closed arithmetic block.</param>
    internal Ffv1TestRangeReader(ReadOnlySpan<byte> source)
    {
        _source = source;
        _position = sizeof(ushort);
        _range = 0xFF00;
        _code = BinaryPrimitives.ReadUInt16BigEndian(source);
    }

    /// <summary>Consumes one binary decision with the transitions from Figure 20.</summary>
    /// <param name="state">The evolving probability estimate.</param>
    /// <returns>The decoded decision.</returns>
    internal bool ReadBit(scoped ref byte state)
    {
        var split = _range - ((_range * state) >> ByteBits);
        var high = _code >= split;
        if (high)
        {
            _code -= split;
            _range -= split;
            state = Ffv1RangeStates.AfterOne[state];
        }
        else
        {
            _range = split;
            state = (byte)(Ffv1RangeStates.StateCount - Ffv1RangeStates.AfterOne[Ffv1RangeStates.StateCount - state]);
        }

        if (_range < Ffv1RangeStates.StateCount)
        {
            _range <<= ByteBits;
            _code = (_code << ByteBits) | (_position < _source.Length ? _source[_position] : 0);
            _position++;
        }

        return high;
    }

    /// <summary>Consumes a Figure 21 integer using the supplied probability states.</summary>
    /// <param name="states">The integer's 32 binary probability states.</param>
    /// <param name="signed">True to consume a sign bit for nonzero values.</param>
    /// <returns>The decoded value.</returns>
    internal int ReadInteger(scoped Span<byte> states, bool signed)
    {
        if (ReadBit(ref states[0]))
        {
            return 0;
        }

        var exponent = 0;
        while (ReadBit(ref states[1 + Math.Min(exponent, LastExponent)]))
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(exponent, ByteBits);
            exponent++;
        }

        var magnitude = 1;
        for (var position = exponent - 1; position >= 0; position--)
        {
            magnitude = (magnitude << 1) | (ReadBit(ref states[MantissaContext + Math.Min(position, LastExponent)]) ? 1 : 0);
        }

        return signed && ReadBit(ref states[SignContext + Math.Min(exponent, LastExponent + 1)]) ? -magnitude : magnitude;
    }
}
