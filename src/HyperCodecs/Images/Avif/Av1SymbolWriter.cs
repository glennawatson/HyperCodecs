// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Writes fixed-cumulative distribution AV1 symbols by choosing the inverse of the normative decoding interval.</summary>
/// <param name="destination">Capacity for all arithmetic bits and the terminating one bit.</param>
internal ref struct Av1SymbolWriter(Span<byte> destination)
{
    /// <summary>The number of low bits held separately from the emitted prefix.</summary>
    private const int Precision = 15;

    /// <summary>The probability of a zero in an equiprobable binary symbol.</summary>
    private const int Half = Av1SymbolReader.Scale / sizeof(ushort);

    /// <summary>The quantization shift for the interval width in AV1 §8.2.6.</summary>
    private const int RangeShift = 8;

    /// <summary>The quantization shift for the cumulative probability in AV1 §8.2.6.</summary>
    private const int ProbabilityShift = 6;

    /// <summary>The minimum width assigned to every symbol interval.</summary>
    private const int MinimumWidth = 4;

    /// <summary>The prefix above the precision window.</summary>
    private Av1BitSink _prefix = new(destination);

    /// <summary>The low bits of the forward interval's inclusive start.</summary>
    private int _low;

    /// <summary>The width of the current interval.</summary>
    private int _range = Av1SymbolReader.Scale;

    /// <summary>Selects a symbol under a fixed cumulative distribution.</summary>
    /// <param name="cumulativeDistribution">The cumulative probabilities in ascending order, ending in 32768.</param>
    /// <param name="value">The symbol to write.</param>
    internal void Write(scoped ReadOnlySpan<ushort> cumulativeDistribution, int value)
    {
        var remaining = cumulativeDistribution.Length - 1 - value;
        var previous = value == 0 ? _range : Boundary(cumulativeDistribution[value - 1], remaining + 1);
        var boundary = remaining == 0 ? 0 : Boundary(cumulativeDistribution[value], remaining);
        Select(_range - previous, previous - boundary);
    }

    /// <summary>Selects symbol zero in an alphabet whose remaining symbols are not used.</summary>
    /// <param name="probability">The cumulative probability at symbol zero.</param>
    /// <param name="symbols">The number of symbols in the alphabet.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void WriteFirst(int probability, int symbols) => Select(0, _range - Boundary(probability, symbols - 1));

    /// <summary>Selects one of the two intervals of a binary symbol.</summary>
    /// <param name="probability">The cumulative probability of zero.</param>
    /// <param name="value">The symbol, zero or one.</param>
    internal void WriteBit(int probability, int value)
    {
        var upper = Boundary(probability, 1);
        var lower = _range - upper;
        if (value == 0)
        {
            Select(0, lower);
            return;
        }

        Select(lower, upper);
    }

    /// <summary>Writes an AV1 arithmetic literal using equiprobable bits.</summary>
    /// <param name="value">The value's low bits.</param>
    /// <param name="count">The number of bits to encode.</param>
    internal void WriteLiteral(int value, int count)
    {
        for (var bit = count - 1; bit >= 0; bit--)
        {
            WriteBit(Half, (value >> bit) & 1);
        }
    }

    /// <summary>Writes an AV1 NS symbol uniformly distributed over a bounded alphabet.</summary>
    /// <param name="value">The value to encode.</param>
    /// <param name="symbols">The number of possible values.</param>
    internal void WriteNonSymmetric(int value, int symbols)
    {
        var bits = BitOperations.Log2((uint)symbols);
        var pivot = (1 << (bits + 1)) - symbols;
        if (value < pivot)
        {
            WriteLiteral(value, bits);
            return;
        }

        WriteLiteral(value + pivot, bits + 1);
    }

    /// <summary>Chooses a code point ending in the required marker followed by zero padding.</summary>
    /// <returns>The number of complete output bytes.</returns>
    internal int Finish()
    {
        // At least one value congruent to half the precision window is inside the normalized interval.
        _prefix.Carry(_low > Half ? 1 : 0);
        _prefix.Write(1, 1);
        return _prefix.ByteLength;
    }

    /// <summary>Computes the normative inverse interval boundary for a cumulative probability.</summary>
    /// <param name="probability">The cumulative probability of the selected symbol.</param>
    /// <param name="remaining">The number of intervals following that symbol.</param>
    /// <returns>The inverse boundary, measured from the upper end of the interval.</returns>
    private readonly int Boundary(int probability, int remaining) =>
        (((_range >> RangeShift) * ((Av1SymbolReader.Scale - probability) >> ProbabilityShift)) >> 1) + (MinimumWidth * remaining);

    /// <summary>Moves into the selected interval, normalizes its width and appends the newly exposed prefix bits.</summary>
    /// <param name="offset">The forward offset from the start of the previous interval.</param>
    /// <param name="range">The width of the selected interval.</param>
    private void Select(int offset, int range)
    {
        var shift = Precision - BitOperations.Log2((uint)range);
        var start = _low + offset;
        _prefix.Carry(start >> Precision);
        var shifted = (start & (Av1SymbolReader.Scale - 1)) << shift;
        _prefix.Write(shifted >> Precision, shift);
        _low = shifted & (Av1SymbolReader.Scale - 1);
        _range = range << shift;
    }
}
