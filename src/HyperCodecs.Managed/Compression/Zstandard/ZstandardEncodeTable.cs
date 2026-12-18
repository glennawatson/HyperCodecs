// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Maps a known next state and symbol to the bits and previous state to encode.</summary>
internal sealed class ZstandardEncodeTable
{
    /// <summary>The inverse state table indexed by symbol, then next state.</summary>
    private readonly ZstandardEncodeTransition[] _inverse;

    /// <summary>The initial encoder state for each symbol when no following transition is stored.</summary>
    private readonly byte[] _last;

    /// <summary>Initializes a new instance of the <see cref="ZstandardEncodeTable"/> class.</summary>
    /// <param name="probabilities">The predefined distribution for the chosen alphabet.</param>
    /// <param name="accuracy">The initial state width in bits.</param>
    internal ZstandardEncodeTable(ReadOnlySpan<short> probabilities, int accuracy)
    {
        Accuracy = accuracy;
        var count = 1 << accuracy;
        var states = new ZstandardFiniteStateEntry[count];
        ZstandardFiniteStateTable.Fill(probabilities, accuracy, states);
        _inverse = new ZstandardEncodeTransition[count * probabilities.Length];
        _last = new byte[probabilities.Length];
        for (var index = 0; index < states.Length; index++)
        {
            var entry = states[index];
            _last[entry.Symbol] = (byte)index;
            var first = (entry.Symbol << accuracy) + entry.Baseline;
            var limit = 1 << entry.BitCount;
            for (var bits = 0; bits < limit; bits++)
            {
                _inverse[first + bits] = new((byte)index, (byte)bits, entry.BitCount);
            }
        }
    }

    /// <summary>Gets the bit width of the first state emitted by the decoder.</summary>
    internal int Accuracy { get; }

    /// <summary>Chooses a valid final state for a known symbol.</summary>
    /// <param name="symbol">The code of the final sequence's value.</param>
    /// <returns>A state with that code.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int LastState(int symbol) => _last[symbol];

    /// <summary>Finds the preceding encoder state and writes the transition to the known next state.</summary>
    /// <param name="symbol">The code that the preceding state must emit.</param>
    /// <param name="followingState">The state already established for the next sequence.</param>
    /// <param name="bits">The forward-writing sequence bitstream.</param>
    /// <returns>The preceding state.</returns>
    internal int WritePrevious(int symbol, int followingState, scoped ref ZstandardSequenceBitWriter bits)
    {
        var transition = _inverse[(symbol << Accuracy) + followingState];
        bits.Write(transition.Bits, transition.BitCount);
        return transition.PreviousState;
    }
}
