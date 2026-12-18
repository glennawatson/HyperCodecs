// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.Avif;

/// <summary>Decodes arithmetic-coded AV1 tile symbols and verifies termination.</summary>
internal ref struct Av1SymbolReader
{
    /// <summary>The denominator of a cumulative probability.</summary>
    internal const int Scale = 32_768;

    /// <summary>The precision of the normalized value.</summary>
    private const int ValueBits = 15;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The shift applied to cumulative probabilities before multiplication.</summary>
    private const int ProbabilityShift = 6;

    /// <summary>The minimum range reserved for each remaining symbol.</summary>
    private const int MinimumProbability = 4;

    /// <summary>The cumulative probability of an unbiased zero bit.</summary>
    private const int Half = Scale / sizeof(ushort);

    /// <summary>Whether this tile adapts probabilities after each symbol.</summary>
    private readonly bool _adapt;

    /// <summary>The bits physically available in the tile.</summary>
    private MostSignificantBitReader _bits;

    /// <summary>The normalized arithmetic coding interval.</summary>
    private int _range;

    /// <summary>The inverted offset within the current interval.</summary>
    private int _value;

    /// <summary>Initializes a new instance of the <see cref="Av1SymbolReader"/> struct.</summary>
    /// <param name="tile">The tile payload bytes.</param>
    /// <param name="adapt">True if the tile's cumulative distributions are updated as symbols are decoded.</param>
    /// <exception cref="InvalidDataException">The tile is empty.</exception>
    internal Av1SymbolReader(ReadOnlySpan<byte> tile, bool adapt)
    {
        if (tile.IsEmpty)
        {
            throw new InvalidDataException("The AV1 frame has no tile payload.");
        }

        _bits = new(tile);
        _range = Scale;
        _adapt = adapt;
        _value = (Scale - 1) ^ (int)_bits.Read(ValueBits);
    }

    /// <summary>Reads a symbol under the given cumulative distribution.</summary>
    /// <param name="cumulativeDistribution">The cumulative probabilities in ascending order, ending in 32768.</param>
    /// <returns>The index of the decoded symbol.</returns>
    internal int Read(scoped ReadOnlySpan<ushort> cumulativeDistribution)
    {
        var highest = cumulativeDistribution.Length - 1;
        var previous = Boundary(cumulativeDistribution[0], highest);
        if (_value >= previous)
        {
            Normalize(_range - previous, _value - previous);
            return 0;
        }

        if (Avx2.IsSupported && cumulativeDistribution.Length == Vector256<int>.Count)
        {
            return ReadEight(cumulativeDistribution, highest);
        }

        for (var symbol = 1; symbol < highest; symbol++)
        {
            var boundary = Boundary(cumulativeDistribution[symbol], highest - symbol);
            if (_value >= boundary)
            {
                Normalize(previous - boundary, _value - boundary);
                return symbol;
            }

            previous = boundary;
        }

        Normalize(previous, _value);
        return highest;
    }

    /// <summary>Reads a multi-symbol value and updates its cumulative distribution if enabled.</summary>
    /// <param name="cumulativeDistribution">The cumulative probabilities in ascending order.</param>
    /// <param name="count">The saturated adaptation count for this context.</param>
    /// <returns>The decoded symbol.</returns>
    internal int ReadAdaptive(scoped Span<ushort> cumulativeDistribution, scoped ref byte count)
    {
        var symbol = Read(cumulativeDistribution);
        if (_adapt)
        {
            Av1CumulativeDistributionAdaptation.Update(cumulativeDistribution, ref count, symbol);
        }

        return symbol;
    }

    /// <summary>Consumes symbol zero, leaving the reader unchanged if another symbol was selected.</summary>
    /// <param name="probability">The cumulative probability of symbol zero.</param>
    /// <param name="alphabetSize">The number of possible symbols.</param>
    /// <returns>True if symbol zero was present.</returns>
    internal bool TryReadFirst(int probability, int alphabetSize)
    {
        var boundary = Boundary(probability, alphabetSize - 1);
        if (_value < boundary)
        {
            return false;
        }

        Normalize(_range - boundary, _value - boundary);
        return true;
    }

    /// <summary>Reads a binary symbol without changing its probability.</summary>
    /// <param name="probability">The cumulative probability of zero.</param>
    /// <returns>Zero or one.</returns>
    internal int ReadBit(int probability)
    {
        var boundary = Boundary(probability, 1);
        if (_value >= boundary)
        {
            Normalize(_range - boundary, _value - boundary);
            return 0;
        }

        Normalize(boundary, _value);
        return 1;
    }

    /// <summary>Reads a binary symbol and updates the specified context when adaptation is enabled.</summary>
    /// <param name="cumulativeDistribution">The context's cumulative probability and observation count.</param>
    /// <returns>Zero or one.</returns>
    internal int ReadAdaptiveBit(scoped ref Av1BinaryCumulativeDistribution cumulativeDistribution)
    {
        var bit = ReadBit(cumulativeDistribution.Probability);
        if (_adapt)
        {
            cumulativeDistribution.Update(bit);
        }

        return bit;
    }

    /// <summary>Reads a fixed-width literal using equiprobable arithmetic symbols.</summary>
    /// <param name="count">The number of encoded bits.</param>
    /// <returns>The decoded literal.</returns>
    internal int ReadLiteral(int count)
    {
        var value = 0;
        for (var bit = 0; bit < count; bit++)
        {
            value = (value << 1) | ReadBit(Half);
        }

        return value;
    }

    /// <summary>Reads an AV1 NS symbol uniformly distributed over a bounded alphabet.</summary>
    /// <param name="symbols">The number of possible values.</param>
    /// <returns>The decoded value.</returns>
    internal int ReadNonSymmetric(int symbols)
    {
        // AV1 §4.10.10 and §8.2.4: values below the pivot use one fewer bit.
        var bits = BitOperations.Log2((uint)symbols);
        var pivot = (1 << (bits + 1)) - symbols;
        var prefix = ReadLiteral(bits);
        return prefix < pivot ? prefix : (prefix << 1) + ReadLiteral(1) - pivot;
    }

    /// <summary>Consumes the required terminal one bit and the tile's zero padding.</summary>
    /// <param name="cancellationToken">Cancels validation of long padding.</param>
    /// <exception cref="InvalidDataException">The tile has no valid termination at the arithmetic bit position.</exception>
    internal void Finish(CancellationToken cancellationToken)
    {
        var position = _bits.BitPosition - ValueBits;
        if (_bits.BitsLeft <= -ValueBits)
        {
            throw new InvalidDataException("Truncated AV1 arithmetic-coded tile.");
        }

        _bits.Seek(position);
        if (!_bits.ReadBit())
        {
            throw new InvalidDataException("AV1 tile has no terminal one bit.");
        }

        while (_bits.BitsLeft != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_bits.Read((int)Math.Min(_bits.BitsLeft, ByteBits)) != 0)
            {
                throw new InvalidDataException("AV1 tile has nonzero padding.");
            }
        }
    }

    /// <summary>Computes the arithmetic boundary below one symbol.</summary>
    /// <param name="probability">The cumulative probability at the symbol.</param>
    /// <param name="after">The number of lower intervals that need a minimum range.</param>
    /// <returns>The lower bound of the symbol interval.</returns>
    private readonly int Boundary(int probability, int after) =>
        (((_range >> ByteBits) * ((Scale - probability) >> ProbabilityShift)) >> 1) + (MinimumProbability * after);

    /// <summary>Locates an eight-symbol interval by testing all cumulative boundaries at once.</summary>
    /// <param name="cumulativeDistribution">The eight cumulative probabilities.</param>
    /// <param name="highest">The last symbol index.</param>
    /// <returns>The decoded nonzero symbol.</returns>
    private int ReadEight(scoped ReadOnlySpan<ushort> cumulativeDistribution, int highest)
    {
        var probabilities = Vector256.WidenLower(Vector128.Create(cumulativeDistribution).ToVector256Unsafe()).AsInt32();
        var inverse = (Vector256.Create(Scale) - probabilities) >> ProbabilityShift;
        var scaled = (inverse * Vector256.Create(_range >> ByteBits)) >> 1;
        var remaining = Vector256.Create(highest) - Vector256<int>.Indices;
        var boundaries = scaled + (remaining * Vector256.Create(MinimumProbability));
        var matches = Vector256.GreaterThanOrEqual(Vector256.Create(_value), boundaries).ExtractMostSignificantBits();
        var symbol = BitOperations.TrailingZeroCount(matches);
        var boundary = Boundary(cumulativeDistribution[symbol], highest - symbol);
        var previous = Boundary(cumulativeDistribution[symbol - 1], highest - symbol + 1);
        Normalize(previous - boundary, _value - boundary);
        return symbol;
    }

    /// <summary>Renormalizes the chosen interval and shifts in the next encoded bits.</summary>
    /// <param name="range">The interval width.</param>
    /// <param name="value">The inverted offset within the interval.</param>
    private void Normalize(int range, int value)
    {
        var shift = ValueBits - BitOperations.Log2((uint)range);
        _range = range << shift;
        _value = (int)_bits.Read(shift) ^ (((value + 1) << shift) - 1);
    }
}
