// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Constructs decoder transitions from the probability descriptions in RFC 8878 §4.1.1.</summary>
internal static class ZstandardFiniteStateTable
{
    /// <summary>The smallest supported accuracy exponent.</summary>
    private const int MinimumAccuracy = 5;

    /// <summary>The largest alphabet represented by one probability description.</summary>
    private const int MaximumSymbols = byte.MaxValue + 1;

    /// <summary>The width of the accuracy field before adding the minimum.</summary>
    private const int AccuracyBits = 4;

    /// <summary>The width of each following-zero count.</summary>
    private const int ZeroRunBits = 2;

    /// <summary>The zero run value that indicates another group follows.</summary>
    private const int ExtendedZeroRun = (1 << ZeroRunBits) - 1;

    /// <summary>The right shift from an aligned bit position to a byte offset.</summary>
    private const int ByteShift = 3;

    /// <summary>The number of bits added to align the final byte.</summary>
    private const int ByteAlignment = (1 << ByteShift) - 1;

    /// <summary>The first fractional term in the table's symbol-spreading step.</summary>
    private const int EighthShift = 3;

    /// <summary>The additive term in the table's symbol-spreading step.</summary>
    private const int SpreadBias = 3;

    /// <summary>Reads a forward probability description and fills its complete decoding table.</summary>
    /// <param name="description">The data starting at the table description.</param>
    /// <param name="alphabetSize">The number of allowed symbols.</param>
    /// <param name="maximumAccuracy">The largest supported accuracy for this alphabet.</param>
    /// <param name="table">Receives the decoding states.</param>
    /// <param name="accuracy">The bit width of an initial state.</param>
    /// <returns>The bytes consumed by the description, including alignment.</returns>
    /// <exception cref="InvalidDataException">The description overruns its alphabet, accuracy or input.</exception>
    internal static int ReadDescription(
        ReadOnlySpan<byte> description,
        int alphabetSize,
        int maximumAccuracy,
        Span<ZstandardFiniteStateEntry> table,
        out int accuracy)
    {
        var bits = new LeastSignificantBitReader(description);
        accuracy = (int)bits.Read(AccuracyBits) + MinimumAccuracy;
        if (accuracy > maximumAccuracy)
        {
            throw new InvalidDataException("A Zstandard entropy table exceeds the alphabet's accuracy limit.");
        }

        Span<short> probabilities = stackalloc short[MaximumSymbols];
        var count = ReadProbabilities(ref bits, probabilities[..alphabetSize], accuracy);
        Fill(probabilities[..count], accuracy, table);
        return (int)((bits.BitPosition + ByteAlignment) >> ByteShift);
    }

    /// <summary>Fills a decoding table from a valid distribution with a total of two to the specified power.</summary>
    /// <param name="probabilities">The probabilities in symbol order, with -1 denoting a single reserved state.</param>
    /// <param name="accuracy">The base-two logarithm of the table size.</param>
    /// <param name="table">Receives the decoding states.</param>
    internal static void Fill(ReadOnlySpan<short> probabilities, int accuracy, Span<ZstandardFiniteStateEntry> table)
    {
        var states = table[..(1 << accuracy)];
        Span<ushort> next = stackalloc ushort[MaximumSymbols];
        var high = ReserveRareSymbols(probabilities, states, next);
        PlaceFrequentSymbols(probabilities, states, high);
        for (var state = 0; state < states.Length; state++)
        {
            var symbol = states[state].Symbol;
            var rank = next[symbol];
            next[symbol]++;
            var bitCount = accuracy - BitOperations.Log2(rank);
            states[state] = new((ushort)((rank << bitCount) - states.Length), symbol, (byte)bitCount);
        }
    }

    /// <summary>Reads the normalized probabilities and checks that at least two symbols are represented.</summary>
    /// <param name="bits">The forward table-description bits.</param>
    /// <param name="probabilities">Space for the complete alphabet.</param>
    /// <param name="accuracy">The declared table accuracy.</param>
    /// <returns>The number of symbols up to and including the last represented symbol.</returns>
    /// <exception cref="InvalidDataException">The table is truncated or does not describe the full probability mass.</exception>
    private static int ReadProbabilities(scoped ref LeastSignificantBitReader bits, scoped Span<short> probabilities, int accuracy)
    {
        var available = 1 << accuracy;
        var symbol = 0;
        var represented = 0;
        while (available > 0 && symbol < probabilities.Length && !bits.IsOverrun)
        {
            var probability = ReadProbability(ref bits, available);
            probabilities[symbol] = (short)probability;
            symbol++;
            if (probability == 0)
            {
                symbol += ReadZeroRun(ref bits, probabilities[symbol..]);
                continue;
            }

            available -= Math.Abs(probability);
            represented++;
        }

        const int MinimumSymbols = 2;
        if (available != 0 || represented < MinimumSymbols || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid or truncated Zstandard probability distribution.");
        }

        return symbol;
    }

    /// <summary>Reads the variable-width value for one probability, offset to represent -1.</summary>
    /// <param name="bits">The forward table-description bits.</param>
    /// <param name="available">The probability mass still unassigned.</param>
    /// <returns>The signed normalized probability.</returns>
    private static int ReadProbability(scoped ref LeastSignificantBitReader bits, int available)
    {
        var lowWidth = BitOperations.Log2((uint)(available + 1));
        var threshold = 1 << lowWidth;
        const int EndpointBias = 2;
        var shortValues = (threshold << 1) - available - EndpointBias;
        var low = (int)bits.Peek(lowWidth);
        if (low < shortValues)
        {
            bits.Skip(lowWidth);
            return low - 1;
        }

        var value = (int)bits.Read(lowWidth + 1);
        return (value >= threshold ? value - shortValues : value) - 1;
    }

    /// <summary>Reads the run of omitted probabilities following a zero.</summary>
    /// <param name="bits">The forward table-description bits.</param>
    /// <param name="probabilities">The remaining symbols in the alphabet.</param>
    /// <returns>The number of positions cleared.</returns>
    /// <exception cref="InvalidDataException">The runs continue beyond the alphabet.</exception>
    private static int ReadZeroRun(scoped ref LeastSignificantBitReader bits, scoped Span<short> probabilities)
    {
        var length = 0;
        int chunk;
        do
        {
            chunk = (int)bits.Read(ZeroRunBits);
            length += chunk;
            if (length > probabilities.Length)
            {
                throw new InvalidDataException("A Zstandard table's zero run exceeds its alphabet.");
            }
        }
        while (chunk == ExtendedZeroRun);

        probabilities[..length].Clear();
        return length;
    }

    /// <summary>Assigns rare symbols at the end of the table and initializes each symbol's transition rank.</summary>
    /// <param name="probabilities">The normalized probabilities in symbol order.</param>
    /// <param name="table">The table being populated.</param>
    /// <param name="next">The starting rank of each symbol.</param>
    /// <returns>The highest position available to other symbols.</returns>
    private static int ReserveRareSymbols(ReadOnlySpan<short> probabilities, Span<ZstandardFiniteStateEntry> table, Span<ushort> next)
    {
        var high = table.Length - 1;
        for (var symbol = 0; symbol < probabilities.Length; symbol++)
        {
            var probability = probabilities[symbol];
            next[symbol] = (ushort)Math.Abs(probability);
            if (probability != -1)
            {
                continue;
            }

            table[high] = new(0, (byte)symbol, 0);
            high--;
        }

        return high;
    }

    /// <summary>Distributes the non-rare symbols over the unassigned positions.</summary>
    /// <param name="probabilities">The normalized probabilities in symbol order.</param>
    /// <param name="table">The table being populated.</param>
    /// <param name="high">The highest position not reserved for a rare symbol.</param>
    private static void PlaceFrequentSymbols(ReadOnlySpan<short> probabilities, Span<ZstandardFiniteStateEntry> table, int high)
    {
        var position = 0;
        var mask = table.Length - 1;
        var step = (table.Length >> 1) + (table.Length >> EighthShift) + SpreadBias;
        for (var symbol = 0; symbol < probabilities.Length; symbol++)
        {
            for (var remaining = probabilities[symbol]; remaining > 0; remaining--)
            {
                table[position] = new(0, (byte)symbol, 0);
                do
                {
                    position = (position + step) & mask;
                }
                while (position > high);
            }
        }
    }
}
