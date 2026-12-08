// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig;

/// <summary>Decodes one T.82 stripe using the probability states for its resolution and plane.</summary>
internal ref struct JbigArithmeticDecoder
{
    /// <summary>The number of bits below the code comparison point.</summary>
    private const int FractionBits = 16;

    /// <summary>The number of bits per input byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The adaptive probability states.</summary>
    private readonly Span<byte> _states;

    /// <summary>The remaining escaped stripe bytes.</summary>
    private ReadOnlySpan<byte> _data;

    /// <summary>The current interval width.</summary>
    private uint _interval;

    /// <summary>The code value relative to the current interval.</summary>
    private uint _code;

    /// <summary>The number of input bits available before another byte is needed.</summary>
    private int _bits;

    /// <summary>Initializes a new instance of the <see cref="JbigArithmeticDecoder"/> struct with the supplied probability states.</summary>
    /// <param name="data">The escaped stripe payload, excluding its terminating marker.</param>
    /// <param name="states">The writable probability states for the stripe.</param>
    internal JbigArithmeticDecoder(ReadOnlySpan<byte> data, Span<byte> states)
    {
        _data = data;
        _states = states;
        _interval = JbigTables.NormalizedInterval << 1;
        _code = (((ReadByte() << ByteBits) | ReadByte()) << ByteBits) | ReadByte();
        _code <<= ByteBits;
        _bits = ByteBits;
    }

    /// <summary>Reads a binary symbol and adapts its context.</summary>
    /// <param name="context">The model context of the symbol.</param>
    /// <returns>The decoded bit.</returns>
    internal int Read(int context)
    {
        var state = _states[context];
        var moreProbableSymbol = state & JbigTables.SymbolBit;
        var entry = JbigTables.ProbabilityStates[state & JbigTables.StateMask];
        var lessProbableSymbolInterval = entry >> JbigTables.IntervalShift;
        _interval -= lessProbableSymbolInterval;

        var inLowerInterval = _code < (_interval << FractionBits);
        if (inLowerInterval && _interval >= JbigTables.NormalizedInterval)
        {
            return moreProbableSymbol == 0 ? 0 : 1;
        }

        var isMoreProbableSymbol = inLowerInterval == (_interval >= lessProbableSymbolInterval);
        if (!inLowerInterval)
        {
            _code -= _interval << FractionBits;
            _interval = lessProbableSymbolInterval;
        }

        // The low byte combines NLPS and the switch bit; the other transition never switches.
        var transition = isMoreProbableSymbol ? (byte)(entry >> JbigTables.MoreProbableSymbolShift) : (byte)entry;
        _states[context] = (byte)(moreProbableSymbol ^ transition);
        Renormalize();
        return (moreProbableSymbol == 0) == isMoreProbableSymbol ? 0 : 1;
    }

    /// <summary>Restores the normalized arithmetic interval, pulling whole input bytes as needed.</summary>
    private void Renormalize()
    {
        while (_interval < JbigTables.NormalizedInterval)
        {
            _interval <<= 1;
            _code <<= 1;
            _bits--;
            if (_bits != 0)
            {
                continue;
            }

            _code |= ReadByte() << ByteBits;
            _bits = ByteBits;
        }
    }

    /// <summary>Removes stripe byte stuffing and supplies implicit zero padding at the stripe end.</summary>
    /// <returns>The next arithmetic-coded byte.</returns>
    private uint ReadByte()
    {
        if (_data.IsEmpty)
        {
            return 0;
        }

        var value = _data[0];
        _data = _data[(value == JbigMarkers.Escape ? sizeof(ushort) : 1)..];
        return value;
    }
}
