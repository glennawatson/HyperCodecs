// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Builds and reads the canonical reversed-stream prefix codes defined by RFC 8878 §4.2.</summary>
internal static class ZstandardHuffmanTable
{
    /// <summary>The largest lookup table needed for a Zstandard literal alphabet.</summary>
    internal const int MaximumEntries = 1 << ZstandardHuffmanWeights.MaximumDepth;

    /// <summary>The shift placing the prefix length above the literal in a packed entry.</summary>
    private const int LengthShift = 8;

    /// <summary>Reads a tree and expands each prefix into all of its fixed-width lookup slots.</summary>
    /// <param name="source">The full literals block beginning with the tree description.</param>
    /// <param name="table">The reusable prefix table.</param>
    /// <param name="depth">The number of bits used for each lookup.</param>
    /// <returns>The number of header bytes, excluding the literal bitstreams.</returns>
    internal static int Read(ReadOnlySpan<byte> source, Span<ushort> table, out int depth)
    {
        Span<byte> weights = stackalloc byte[ZstandardHuffmanWeights.SymbolCount];
        var consumed = ZstandardHuffmanWeights.Read(source, weights, out var count);
        depth = CompleteWeights(weights, count);
        ExpandWeights(weights[..(count + 1)], table, depth);
        return consumed;
    }

    /// <summary>Decodes one byte per symbol and checks that the stream ends at the final code.</summary>
    /// <param name="source">The complete reverse Huffman bitstream.</param>
    /// <param name="destination">The exact size of the regenerated literals.</param>
    /// <param name="table">The prefix lookup table.</param>
    /// <param name="depth">The number of bits to inspect at each position.</param>
    /// <exception cref="InvalidDataException">The bitstream does not yield exactly the declared literals.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, ReadOnlySpan<ushort> table, int depth)
    {
        var bits = new ZstandardReverseBits(source);
        for (var index = 0; index < destination.Length; index++)
        {
            var entry = table[bits.PeekPadded(depth)];
            bits.SkipCode(entry >> LengthShift);
            destination[index] = (byte)entry;
        }

        if (bits.RemainingBits != 0)
        {
            throw new InvalidDataException("Trailing bits after the final Zstandard Huffman literal.");
        }
    }

    /// <summary>Infers the final symbol's weight so the canonical code exactly fills a power of two.</summary>
    /// <param name="weights">The explicit symbols followed by space for the final one.</param>
    /// <param name="count">The number of explicit symbols.</param>
    /// <returns>The resulting Huffman depth.</returns>
    /// <exception cref="InvalidDataException">Weights exceed the allowed depth or do not form a complete tree.</exception>
    private static int CompleteWeights(Span<byte> weights, int count)
    {
        uint used = 0;
        foreach (var weight in weights[..count])
        {
            if (weight > ZstandardHuffmanWeights.MaximumDepth)
            {
                throw new InvalidDataException("A Zstandard Huffman weight exceeds the maximum allowed.");
            }

            used += (1U << weight) >> 1;
        }

        var depth = BitOperations.Log2(used) + 1;
        var remaining = (1U << depth) - used;
        if (used == 0 || depth > ZstandardHuffmanWeights.MaximumDepth || !BitOperations.IsPow2(remaining))
        {
            throw new InvalidDataException("The Zstandard Huffman tree is incomplete or too deep.");
        }

        weights[count] = (byte)(BitOperations.Log2(remaining) + 1);
        return depth;
    }

    /// <summary>Places prefixes from the longest code to the shortest, in symbol order within each weight.</summary>
    /// <param name="weights">The complete alphabet's weights.</param>
    /// <param name="table">Receives the expanded prefix lookup.</param>
    /// <param name="depth">The number of bits to inspect at each position.</param>
    private static void ExpandWeights(ReadOnlySpan<byte> weights, Span<ushort> table, int depth)
    {
        Span<int> positions = stackalloc int[ZstandardHuffmanWeights.MaximumDepth + 1];
        positions.Clear();
        foreach (var weight in weights)
        {
            positions[weight]++;
        }

        AssignStartingPositions(positions, depth);
        for (var symbol = 0; symbol < weights.Length; symbol++)
        {
            var weight = weights[symbol];
            if (weight == 0)
            {
                continue;
            }

            var repetition = 1 << (weight - 1);
            var bitCount = depth + 1 - weight;
            table.Slice(positions[weight], repetition).Fill((ushort)((bitCount << LengthShift) | symbol));
            positions[weight] += repetition;
        }
    }

    /// <summary>Turns the count at each nonzero weight into the first position for that weight.</summary>
    /// <param name="positions">The nonzero weight counts, replaced with their position.</param>
    /// <param name="depth">The number of weights used by the completed tree.</param>
    private static void AssignStartingPositions(Span<int> positions, int depth)
    {
        var start = 0;
        for (var weight = 1; weight <= depth; weight++)
        {
            var count = positions[weight];
            positions[weight] = start;
            start += count << (weight - 1);
        }
    }
}
