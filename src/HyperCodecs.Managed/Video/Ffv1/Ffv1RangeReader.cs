// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Reads a bounded FFV1 arithmetic block under RFC 9043 §3.8.1.</summary>
internal ref struct Ffv1RangeReader
{
    /// <summary>The initial arithmetic interval width.</summary>
    private const uint InitialRange = 0xFF00;

    /// <summary>The shift for one appended byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The sign bit of a subtraction between two range values.</summary>
    private const int SignBit = 31;

    /// <summary>The maximum exponent of an 8-bit difference.</summary>
    private const int DifferenceExponent = 7;

    /// <summary>The last dedicated exponent and mantissa context.</summary>
    private const int LastExponent = 9;

    /// <summary>The last sign context's exponent.</summary>
    private const int LastSignExponent = LastExponent + 1;

    /// <summary>The starting index of the sign contexts.</summary>
    private const int SignContext = 11;

    /// <summary>The starting index of the mantissa contexts.</summary>
    private const int MantissaContext = 22;

    /// <summary>The arithmetic payload, excluding the footer.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The two transitions packed for each probability.</summary>
    private readonly ReadOnlySpan<ushort> _transitions;

    /// <summary>The first source byte outside the current interval.</summary>
    private int _position;

    /// <summary>The code's relative position within the interval.</summary>
    private uint _code;

    /// <summary>The current interval width.</summary>
    private uint _range;

    /// <summary>Initializes a new instance of the <see cref="Ffv1RangeReader"/> struct.</summary>
    /// <param name="source">The nonempty closed arithmetic block.</param>
    /// <param name="transitions">The default or custom transition table.</param>
    internal Ffv1RangeReader(ReadOnlySpan<byte> source, ReadOnlySpan<ushort> transitions)
    {
        _source = source;
        _transitions = transitions;
        _position = sizeof(ushort);
        _code = (uint)((source[0] << ByteBits) | (source.Length > 1 ? source[1] : 0));
        _range = InitialRange;
    }

    /// <summary>Gets whether a closed block has consumed at most its final implied zero byte.</summary>
    internal readonly bool IsValid => _position - 1 <= _source.Length && _code < _range;

    /// <summary>Consumes the RFC 9043 §3.8.1.1.1 sentinel and reuses its lookahead byte as Rice input.</summary>
    /// <returns>The bit reader at the first Golomb-Rice code in the slice.</returns>
    /// <exception cref="InvalidDataException">The range header has no valid transition to sample data.</exception>
    internal MostSignificantBitReader ReadRiceTail()
    {
        var sentinel = (byte)(Ffv1RangeStates.Initial + 1);
        _ = ReadBit(ref sentinel);
        var offset = _position - 1;
        if (!IsValid || offset >= _source.Length)
        {
            throw new InvalidDataException("The FFV1 Golomb-Rice payload is missing or its range header is invalid.");
        }

        return new(_source[offset..]);
    }

    /// <summary>Reads one binary symbol and advances its context probability.</summary>
    /// <param name="state">The probability of a one, updated in place.</param>
    /// <returns>Whether the symbol was one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool ReadBit(scoped ref byte state)
    {
        var upper = (_range * state) >> ByteBits;
        var lower = _range - upper;

        // Both range values fit in 16 bits. The sign of their difference selects the subrange.
        var lowMask = (uint)((int)(_code - lower) >> SignBit);
        var highMask = ~lowMask;
        _code -= lower & highMask;
        _range = (upper & highMask) | (lower & lowMask);
        state = (byte)(_transitions[state] >> (int)(highMask & ByteBits));

        if (_range < Ffv1RangeStates.StateCount)
        {
            _range <<= ByteBits;
            _code = (_code << ByteBits) | (_position < _source.Length ? _source[_position] : 0U);
            _position++;
        }

        return highMask != 0;
    }

    /// <summary>Reads a signed, wrapped 8-bit sample difference using its 32 initialized states.</summary>
    /// <param name="states">The first byte of the selected context group.</param>
    /// <returns>The signed residual.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadDifference(scoped ref byte states)
    {
        if (ReadBit(ref states))
        {
            return 0;
        }

        if (!ReadBit(ref Unsafe.Add(ref states, 1)))
        {
            return ReadBit(ref Unsafe.Add(ref states, SignContext)) ? -1 : 1;
        }

        return ReadLargeDifference(ref states);
    }

    /// <summary>Reads the exponent, mantissa and optional sign of a bounded scalar.</summary>
    /// <param name="states">The symbol's 32 arithmetic contexts.</param>
    /// <param name="signed">Whether the bitstream includes a sign.</param>
    /// <param name="maximumExponent">The greatest exponent allowed for the value being decoded.</param>
    /// <returns>The decoded integer.</returns>
    /// <exception cref="InvalidDataException">The coded magnitude exceeds its limit.</exception>
    internal int ReadInteger(scoped Span<byte> states, bool signed, int maximumExponent)
    {
        ref var first = ref states[0];
        return ReadBit(ref first) ? 0 : ReadNonzero(ref first, signed, maximumExponent);
    }

    /// <summary>Reads a signed high-precision difference from an initialized group of states.</summary>
    /// <param name="states">The first of the 32 states in the group.</param>
    /// <param name="maximumExponent">The sample precision minus one.</param>
    /// <returns>The signed residual.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadWideDifference(scoped ref byte states, int maximumExponent) => ReadBit(ref states) ? 0 : ReadWideNonzero(ref states, maximumExponent);

    /// <summary>Reads the remainder of a high-precision difference after a nonzero flag.</summary>
    /// <param name="states">The first of the 32 states in the group.</param>
    /// <param name="maximumExponent">The sample precision minus one.</param>
    /// <returns>The signed residual.</returns>
    /// <exception cref="InvalidDataException">The coded magnitude exceeds its limit.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int ReadWideNonzero(scoped ref byte states, int maximumExponent) => ReadNonzero(ref states, signed: true, maximumExponent);

    /// <summary>Reads a nonzero magnitude and optional sign within one initialized group.</summary>
    /// <param name="states">The first of the 32 states in the group.</param>
    /// <param name="signed">Whether the encoded magnitude includes a sign.</param>
    /// <param name="maximumExponent">The greatest allowed exponent.</param>
    /// <returns>The residual or header scalar.</returns>
    /// <exception cref="InvalidDataException">The coded magnitude exceeds its limit.</exception>
    private int ReadNonzero(scoped ref byte states, bool signed, int maximumExponent)
    {
        var exponent = 0;
        while (ReadBit(ref Unsafe.Add(ref states, 1 + Math.Min(exponent, LastExponent))))
        {
            if (exponent == maximumExponent)
            {
                throw new InvalidDataException("The FFV1 scalar exceeds its allowed magnitude.");
            }

            exponent++;
        }

        var magnitude = 1;
        for (var shift = exponent - 1; shift >= 0; shift--)
        {
            magnitude = (magnitude << 1) | (ReadBit(ref Unsafe.Add(ref states, MantissaContext + Math.Min(shift, LastExponent))) ? 1 : 0);
        }

        return signed && ReadBit(ref Unsafe.Add(ref states, SignContext + Math.Min(exponent, LastSignExponent))) ? -magnitude : magnitude;
    }

    /// <summary>Finishes a sample difference after reading its nonzero exponent prefix.</summary>
    /// <param name="states">The first byte of the selected context group.</param>
    /// <returns>The signed residual.</returns>
    /// <exception cref="InvalidDataException">The residual exceeds the coded precision.</exception>
    private int ReadLargeDifference(scoped ref byte states)
    {
        var exponent = 1;
        while (ReadBit(ref Unsafe.Add(ref states, 1 + exponent)))
        {
            if (exponent == DifferenceExponent)
            {
                throw new InvalidDataException("The FFV1 sample difference exceeds eight bits.");
            }

            exponent++;
        }

        var magnitude = 1;
        for (var shift = exponent - 1; shift >= 0; shift--)
        {
            magnitude = (magnitude << 1) | (ReadBit(ref Unsafe.Add(ref states, MantissaContext + shift)) ? 1 : 0);
        }

        return ReadBit(ref Unsafe.Add(ref states, SignContext + exponent)) ? -magnitude : magnitude;
    }
}
