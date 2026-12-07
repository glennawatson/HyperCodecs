// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Reads the raw and entropy-coded Huffman weight lists from RFC 8878 §4.2.1.</summary>
internal static class ZstandardHuffmanWeights
{
    /// <summary>The highest allowed Huffman weight and longest prefix width.</summary>
    internal const int MaximumDepth = 11;

    /// <summary>The number of possible byte symbols in the Huffman alphabet.</summary>
    internal const int SymbolCount = byte.MaxValue + 1;

    /// <summary>The first header byte selecting direct four-bit weights.</summary>
    private const int DirectThreshold = 128;

    /// <summary>The number of bits per direct weight.</summary>
    private const int DirectBits = 4;

    /// <summary>The accuracy limit of the finite-state Huffman weight table.</summary>
    private const int WeightAccuracy = 6;

    /// <summary>Reads the explicitly stored weights preceding the literal bitstreams.</summary>
    /// <param name="source">The bytes beginning at the tree header.</param>
    /// <param name="weights">Receives all weights except the implied last symbol.</param>
    /// <param name="count">The number of weights stored in the header.</param>
    /// <returns>The total header length in bytes.</returns>
    /// <exception cref="InvalidDataException">The header or its weight data is missing.</exception>
    internal static int Read(ReadOnlySpan<byte> source, Span<byte> weights, out int count)
    {
        if (source.IsEmpty)
        {
            throw new InvalidDataException("A Zstandard Huffman tree has no header.");
        }

        var header = source[0];
        return header >= DirectThreshold ? ReadDirect(source[1..], header - (DirectThreshold - 1), weights, out count) : ReadCompressed(source[1..], header, weights, out count);
    }

    /// <summary>Reads packed high-then-low nibbles.</summary>
    /// <param name="source">The bytes following the tree header byte.</param>
    /// <param name="length">The number of explicit weights.</param>
    /// <param name="weights">Receives the decoded weight list.</param>
    /// <param name="count">The number of weights written.</param>
    /// <returns>The total header length in bytes.</returns>
    /// <exception cref="InvalidDataException">There are fewer packed nibbles than declared.</exception>
    private static int ReadDirect(ReadOnlySpan<byte> source, int length, Span<byte> weights, out int count)
    {
        var bytes = (length + 1) >> 1;
        if (source.Length < bytes)
        {
            throw new InvalidDataException("Truncated direct Zstandard Huffman weights.");
        }

        const int WeightMask = (1 << DirectBits) - 1;
        for (var index = 0; index < length; index++)
        {
            weights[index] = (byte)((source[index >> 1] >> ((1 - (index & 1)) * DirectBits)) & WeightMask);
        }

        count = length;
        return bytes + 1;
    }

    /// <summary>Expands two interleaved finite-state streams into one list of weights.</summary>
    /// <param name="source">The bytes following the tree header byte.</param>
    /// <param name="length">The number of bytes belonging to the probability table and stream.</param>
    /// <param name="weights">Receives the decoded weight list.</param>
    /// <param name="count">The number of weights written.</param>
    /// <returns>The total header length in bytes.</returns>
    /// <exception cref="InvalidDataException">The finite-state stream or its probability description is incomplete.</exception>
    private static int ReadCompressed(ReadOnlySpan<byte> source, int length, Span<byte> weights, out int count)
    {
        if (length == 0 || length > source.Length)
        {
            throw new InvalidDataException("Missing compressed Zstandard Huffman weights.");
        }

        var packed = source[..length];
        Span<ZstandardFiniteStateEntry> table = stackalloc ZstandardFiniteStateEntry[1 << WeightAccuracy];
        var headerSize = ZstandardFiniteStateTable.ReadDescription(packed, MaximumDepth + 1, WeightAccuracy, table, out var accuracy);
        var bits = new ZstandardReverseBits(packed[headerSize..]);
        count = ReadInterleaved(ref bits, table, accuracy, weights[..(SymbolCount - 1)]);
        return length + 1;
    }

    /// <summary>Decodes alternating weights, including the final symbol from the other state when bits run out.</summary>
    /// <param name="bits">The reverse finite-state bitstream.</param>
    /// <param name="table">The common decoding table.</param>
    /// <param name="accuracy">The initial state width.</param>
    /// <param name="weights">The available literal weight positions.</param>
    /// <returns>The number of decoded weights.</returns>
    /// <exception cref="InvalidDataException">The stream cannot finish within the available weight positions.</exception>
    private static int ReadInterleaved(scoped ref ZstandardReverseBits bits, scoped ReadOnlySpan<ZstandardFiniteStateEntry> table, int accuracy, scoped Span<byte> weights)
    {
        var first = (int)bits.Read(accuracy);
        var second = (int)bits.Read(accuracy);
        for (var index = 0; index < weights.Length - 1; index++)
        {
            var state = table[first];
            weights[index] = state.Symbol;
            if (state.BitCount > bits.RemainingBits)
            {
                weights[index + 1] = table[second].Symbol;
                const int EndingSymbols = 2;
                return index + EndingSymbols;
            }

            first = second;
            second = state.Baseline + (int)bits.Read(state.BitCount);
        }

        throw new InvalidDataException("A Zstandard Huffman tree supplies too many weights.");
    }
}
