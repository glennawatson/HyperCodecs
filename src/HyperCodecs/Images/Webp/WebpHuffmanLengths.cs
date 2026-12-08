// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Webp;

/// <summary>Builds complete deterministic Huffman code lengths for the VP8L alphabets.</summary>
internal static class WebpHuffmanLengths
{
    /// <summary>The green alphabet capacity without the optional color cache.</summary>
    internal const int MaximumAlphabet = 280;

    /// <summary>The largest number of nodes in a tree for that alphabet.</summary>
    private const int MaximumNodes = MaximumAlphabet + MaximumAlphabet - 1;

    /// <summary>Builds frequency-weighted lengths, using a complete bounded tree in the rare overlong case.</summary>
    /// <param name="frequencies">Counts in ascending symbol order.</param>
    /// <param name="lengths">Receives zero for absent symbols and the tree length for each present one.</param>
    /// <param name="maximumLength">The maximum length representable by the target prefix alphabet.</param>
    /// <returns>The number of symbols in the tree.</returns>
    internal static int Build(ReadOnlySpan<int> frequencies, Span<byte> lengths, int maximumLength)
    {
        lengths.Clear();
        Span<int> weights = stackalloc int[MaximumNodes];
        Span<int> parents = stackalloc int[MaximumNodes];
        Span<int> heap = stackalloc int[MaximumAlphabet];
        frequencies.CopyTo(weights);
        var count = FillHeap(frequencies, heap);
        if (count == 1)
        {
            lengths[heap[0]] = 1;
            return count;
        }

        BuildTree(weights, parents, heap, frequencies.Length, count);
        if (!TryReadDepths(frequencies, parents, lengths, maximumLength))
        {
            Balance(frequencies, lengths, count);
        }

        return count;
    }

    /// <summary>Inserts used symbols into the minimum-cost heap in symbol order.</summary>
    /// <param name="frequencies">The symbol counts.</param>
    /// <param name="heap">The index heap.</param>
    /// <returns>The number of inserted symbols.</returns>
    private static int FillHeap(ReadOnlySpan<int> frequencies, Span<int> heap)
    {
        var count = 0;
        for (var symbol = 0; symbol < frequencies.Length; symbol++)
        {
            if (frequencies[symbol] == 0)
            {
                continue;
            }

            Push(heap, count, frequencies, symbol);
            count++;
        }

        return count;
    }

    /// <summary>Merges the two cheapest available nodes until the root is left.</summary>
    /// <param name="weights">The weights of existing leaves and newly created nodes.</param>
    /// <param name="parents">Receives each node's parent index or minus one at the root.</param>
    /// <param name="heap">The minimum-cost heap.</param>
    /// <param name="firstBranch">The first non-leaf node index.</param>
    /// <param name="count">The number of used leaves.</param>
    private static void BuildTree(Span<int> weights, Span<int> parents, Span<int> heap, int firstBranch, int count)
    {
        var branch = firstBranch;
        while (count > 1)
        {
            var left = RemoveMinimum(heap, ref count, weights);
            var right = RemoveMinimum(heap, ref count, weights);
            weights[branch] = weights[left] + weights[right];
            parents[left] = branch;
            parents[right] = branch;
            Push(heap, count, weights, branch);
            count++;
            branch++;
        }

        parents[heap[0]] = -1;
    }

    /// <summary>Moves a new node up the heap while its weight is lower than the parent's.</summary>
    /// <param name="heap">The index heap.</param>
    /// <param name="count">The number of nodes before insertion.</param>
    /// <param name="weights">The node weights by index.</param>
    /// <param name="node">The node index to insert.</param>
    private static void Push(Span<int> heap, int count, ReadOnlySpan<int> weights, int node)
    {
        var position = count;
        while (position > 0)
        {
            var parent = (position - 1) >> 1;
            var other = heap[parent];
            if (weights[other] <= weights[node])
            {
                break;
            }

            heap[position] = other;
            position = parent;
        }

        heap[position] = node;
    }

    /// <summary>Removes the heap root and restores ordering with the final entry.</summary>
    /// <param name="heap">The index heap.</param>
    /// <param name="count">The number of nodes, decreased by one.</param>
    /// <param name="weights">The node weights by index.</param>
    /// <returns>The minimum-cost node index.</returns>
    private static int RemoveMinimum(Span<int> heap, ref int count, ReadOnlySpan<int> weights)
    {
        var minimum = heap[0];
        count--;
        var node = heap[count];
        var position = 0;
        while (((position << 1) + 1) < count)
        {
            var child = (position << 1) + 1;
            if (child + 1 < count && weights[heap[child + 1]] < weights[heap[child]])
            {
                child++;
            }

            if (weights[node] <= weights[heap[child]])
            {
                break;
            }

            heap[position] = heap[child];
            position = child;
        }

        heap[position] = node;
        return minimum;
    }

    /// <summary>Counts the ancestors of each used symbol until the root is reached.</summary>
    /// <param name="frequencies">The original symbol counts.</param>
    /// <param name="parents">The completed tree's parent indices.</param>
    /// <param name="lengths">Receives lengths by symbol index.</param>
    /// <param name="maximumLength">The largest accepted depth.</param>
    /// <returns>Whether every depth is within the allowed range.</returns>
    private static bool TryReadDepths(ReadOnlySpan<int> frequencies, ReadOnlySpan<int> parents, Span<byte> lengths, int maximumLength)
    {
        for (var symbol = 0; symbol < frequencies.Length; symbol++)
        {
            if (frequencies[symbol] == 0)
            {
                continue;
            }

            var depth = 0;
            for (var node = parents[symbol]; node != -1; node = parents[node])
            {
                depth++;
            }

            if (depth > maximumLength)
            {
                return false;
            }

            lengths[symbol] = (byte)depth;
        }

        return true;
    }

    /// <summary>Assigns a complete tree using the two adjacent lengths surrounding the symbol count.</summary>
    /// <param name="frequencies">The original symbol counts.</param>
    /// <param name="lengths">Receives the bounded lengths.</param>
    /// <param name="count">The number of used symbols, greater than one.</param>
    private static void Balance(ReadOnlySpan<int> frequencies, Span<byte> lengths, int count)
    {
        var longer = BitOperations.Log2((uint)(count - 1)) + 1;
        var shorterCount = (1 << longer) - count;
        for (var symbol = 0; symbol < frequencies.Length; symbol++)
        {
            if (frequencies[symbol] == 0)
            {
                continue;
            }

            lengths[symbol] = (byte)(shorterCount > 0 ? longer - 1 : longer);
            shorterCount--;
        }
    }
}
