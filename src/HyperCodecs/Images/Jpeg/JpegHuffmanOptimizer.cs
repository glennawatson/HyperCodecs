// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Builds length-limited JPEG Huffman definitions from scan frequencies (T.81 C and K.2).</summary>
internal static class JpegHuffmanOptimizer
{
    /// <summary>The maximum number of bytes per DHT table, including all possible symbols.</summary>
    internal const int MaximumTableBytes = HeaderBytes + JpegEncoderTables.Alphabet;

    /// <summary>The scratch size for the four possible DHT tables.</summary>
    internal const int MaximumDefinitionBytes = MaximumTableBytes * (JpegEncoderTables.TablePairs + JpegEncoderTables.TablePairs);

    /// <summary>The bytes for one selector and the counts for lengths 1 through 16.</summary>
    private const int HeaderBytes = 1 + JpegHuffman.CodeLengths;

    /// <summary>The largest number of leaves, including the unused terminal code.</summary>
    private const int MaximumLeaves = JpegEncoderTables.Alphabet + 1;

    /// <summary>The largest tree, including internal nodes.</summary>
    private const int MaximumNodes = MaximumLeaves + MaximumLeaves - 1;

    /// <summary>The number of low sort-key bits storing a symbol number plus one.</summary>
    private const int KeySymbolBits = 9;

    /// <summary>The portion of a leaf sort key containing the symbol number plus one.</summary>
    private const ulong KeySymbolMask = (1UL << KeySymbolBits) - 1;

    /// <summary>Builds the selected average and detail definitions and their direct lookup tables.</summary>
    /// <param name="frequencies">The observed symbol counts in average, then detail table order.</param>
    /// <param name="pairs">The number of occupied tables in each class.</param>
    /// <param name="definitions">Space for all generated DHT tables.</param>
    /// <param name="codes">The symbol lookup bank in the same order as the frequencies.</param>
    /// <returns>The number of bytes occupied by the DHT definitions.</returns>
    internal static int Build(ReadOnlySpan<uint> frequencies, int pairs, Span<byte> definitions, Span<uint> codes)
    {
        var written = 0;
        for (var group = 0; group < JpegEncoderTables.TablePairs; group++)
        {
            for (var pair = 0; pair < pairs; pair++)
            {
                var offset = ((group * JpegEncoderTables.TablePairs) + pair) * JpegEncoderTables.Alphabet;
                var table = definitions[written..];
                var selector = (byte)((group << JpegHeader.NibbleBits) | pair);
                var length = Define(frequencies.Slice(offset, JpegEncoderTables.Alphabet), selector, table);
                JpegEncoderTables.AssignCodes(table[..length], codes.Slice(offset, JpegEncoderTables.Alphabet));
                written += length;
            }
        }

        return written;
    }

    /// <summary>Writes a single DHT definition, preserving an unused all-ones code for padding.</summary>
    /// <param name="frequencies">The positive and zero symbol frequencies.</param>
    /// <param name="selector">The packed DHT table class and index.</param>
    /// <param name="destination">Space for the table.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The histogram has no observed symbols.</exception>
    internal static int Define(ReadOnlySpan<uint> frequencies, byte selector, Span<byte> destination)
    {
        Span<ulong> leaves = stackalloc ulong[MaximumLeaves];
        var used = SortLeaves(frequencies, leaves);
        ArgumentOutOfRangeException.ThrowIfEqual(used, 1, nameof(frequencies));
        var sorted = leaves[..used];
        Span<int> lengths = stackalloc int[MaximumLeaves];
        lengths.Clear();
        var longest = CountLengths(sorted, lengths);
        LimitLengths(lengths, longest);
        WriteDefinition(sorted[1..], lengths, selector, destination);
        return HeaderBytes + used - 1;
    }

    /// <summary>Orders the observed symbols and a minimum-weight dummy leaf by weight.</summary>
    /// <param name="frequencies">The histogram of the observed scan symbols.</param>
    /// <param name="leaves">The output leaf keys in ascending order.</param>
    /// <returns>The number of leaves, including the dummy.</returns>
    private static int SortLeaves(ReadOnlySpan<uint> frequencies, Span<ulong> leaves)
    {
        leaves[0] = 1UL << KeySymbolBits;
        var count = 1;
        for (var symbol = 0; symbol < frequencies.Length; symbol++)
        {
            var weight = frequencies[symbol];
            if (weight == 0)
            {
                continue;
            }

            leaves[count] = ((ulong)weight << KeySymbolBits) | (uint)(symbol + 1);
            count++;
        }

        // Pass a cached comparison rather than letting the default sort create one per table.
        leaves[..count].Sort(static (left, right) => left.CompareTo(right));
        return count;
    }

    /// <summary>Combines the two smallest nodes until one root remains, then counts the leaf depths.</summary>
    /// <param name="leaves">The packed leaf keys in ascending weight order.</param>
    /// <param name="lengths">The output histogram indexed by code length.</param>
    /// <returns>The deepest leaf in the tree.</returns>
    private static int CountLengths(ReadOnlySpan<ulong> leaves, Span<int> lengths)
    {
        Span<ulong> weights = stackalloc ulong[MaximumNodes];
        Span<ushort> parents = stackalloc ushort[MaximumNodes];
        for (var index = 0; index < leaves.Length; index++)
        {
            weights[index] = leaves[index] >> KeySymbolBits;
        }

        var lastLeaf = leaves.Length - 1;
        var root = lastLeaf + lastLeaf;
        var leaf = 0;
        var branch = leaves.Length;
        for (var node = leaves.Length; node <= root; node++)
        {
            var left = TakeNode(weights, leaves.Length, node, ref leaf, ref branch);
            var right = TakeNode(weights, leaves.Length, node, ref leaf, ref branch);
            parents[left] = (ushort)node;
            parents[right] = (ushort)node;
            weights[node] = weights[left] + weights[right];
        }

        return CountDepths(parents, leaves.Length, root, lengths);
    }

    /// <summary>Consumes the next lightest entry from the ordered leaf and branch queues.</summary>
    /// <param name="weights">The weights of all initialized nodes.</param>
    /// <param name="leafCount">The index just after the leaf queue.</param>
    /// <param name="branchEnd">The index just after the initialized branch queue.</param>
    /// <param name="leaf">The next unconsumed leaf.</param>
    /// <param name="branch">The next unconsumed branch.</param>
    /// <returns>The chosen node index.</returns>
    private static int TakeNode(ReadOnlySpan<ulong> weights, int leafCount, int branchEnd, ref int leaf, ref int branch)
    {
        if (leaf < leafCount && (branch == branchEnd || weights[leaf] <= weights[branch]))
        {
            var result = leaf;
            leaf++;
            return result;
        }

        var selected = branch;
        branch++;
        return selected;
    }

    /// <summary>Replaces each parent pointer with its node's depth, starting at the root.</summary>
    /// <param name="parents">The nodes' parent indices.</param>
    /// <param name="leafCount">The number of leaves at the start of the node array.</param>
    /// <param name="root">The last node in the array.</param>
    /// <param name="lengths">The output histogram of leaf depths.</param>
    /// <returns>The maximum leaf depth.</returns>
    private static int CountDepths(Span<ushort> parents, int leafCount, int root, Span<int> lengths)
    {
        parents[root] = 0;
        var longest = 0;
        for (var index = root - 1; index >= 0; index--)
        {
            var depth = parents[parents[index]] + 1;
            parents[index] = (ushort)depth;
            if (index >= leafCount)
            {
                continue;
            }

            lengths[depth]++;
            longest = Math.Max(longest, depth);
        }

        return longest;
    }

    /// <summary>Redistributes overly long codes and reserves the last code (T.81 K.2, Figure K.3).</summary>
    /// <param name="lengths">The number of codes of each length, including the dummy.</param>
    /// <param name="longest">The length of the longest code before adjustment.</param>
    private static void LimitLengths(Span<int> lengths, int longest)
    {
        const int Pair = 2;
        for (var length = longest; length > JpegHuffman.CodeLengths; length--)
        {
            while (lengths[length] != 0)
            {
                // Replace two deep siblings with their parent and split a shallower leaf.
                var split = length - Pair;
                while (lengths[split] == 0)
                {
                    split--;
                }

                lengths[length] -= Pair;
                lengths[length - 1]++;
                lengths[split]--;
                lengths[split + 1] += Pair;
            }
        }

        // The last pair reduced above the limit always leaves a code at the limit.
        lengths[Math.Min(longest, JpegHuffman.CodeLengths)]--;
    }

    /// <summary>Emits the counts, followed by observed symbols with the most frequent first.</summary>
    /// <param name="sorted">The observed leaf keys in ascending weight order, excluding the dummy.</param>
    /// <param name="lengths">The adjusted counts indexed by code length.</param>
    /// <param name="selector">The DHT table class and index.</param>
    /// <param name="destination">The destination for the table bytes.</param>
    private static void WriteDefinition(ReadOnlySpan<ulong> sorted, ReadOnlySpan<int> lengths, byte selector, Span<byte> destination)
    {
        destination[0] = selector;
        for (var length = 1; length < HeaderBytes; length++)
        {
            destination[length] = checked((byte)lengths[length]);
        }

        var symbols = destination[HeaderBytes..];
        for (var index = 0; index < sorted.Length; index++)
        {
            symbols[index] = (byte)((sorted[sorted.Length - 1 - index] & KeySymbolMask) - 1);
        }
    }
}
