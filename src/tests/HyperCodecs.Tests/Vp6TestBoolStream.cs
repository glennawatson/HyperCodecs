// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Collects VP6 range coded decisions and encodes them with the VP8 bool encoder, which uses the same arithmetic code.</summary>
internal sealed class Vp6TestBoolStream
{
    /// <summary>The probability of an even-odds decision.</summary>
    internal const int Even = 128;

    /// <summary>The bits of a coded probability.</summary>
    private const int ProbabilityBits = 7;

    /// <summary>The entries per tree node: a jump or leaf, then a probability index.</summary>
    private const int TreeEntryLength = 2;

    /// <summary>The bytes reserved beyond one per decision, for the flush.</summary>
    private const int SlackBytes = 16;

    /// <summary>The decisions in order.</summary>
    private readonly List<Vp6TestDecision> _decisions = [];

    /// <summary>Writes one decision.</summary>
    /// <param name="one">Whether the decision is one.</param>
    /// <param name="probability">The probability of zero.</param>
    internal void Bool(bool one, int probability) => _decisions.Add(new(one, probability));

    /// <summary>Writes an even-odds decision.</summary>
    /// <param name="one">Whether the decision is one.</param>
    internal void Flag(bool one) => Bool(one, Even);

    /// <summary>Writes an unsigned value of even-odds decisions, most significant first.</summary>
    /// <param name="value">The value.</param>
    /// <param name="bits">The number of decisions.</param>
    internal void Literal(int value, int bits)
    {
        for (var bit = bits - 1; bit >= 0; bit--)
        {
            Flag(((value >> bit) & 1) != 0);
        }
    }

    /// <summary>Writes a coded probability, which the decoder reads as seven bits doubled.</summary>
    /// <param name="probability">An even probability from 2 to 254, or 1 written as zero.</param>
    internal void Probability(int probability) => Literal(probability >> 1, ProbabilityBits);

    /// <summary>Writes the path to a leaf of a decision tree laid out as the VP6 decoder reads it.</summary>
    /// <param name="tree">The tree: pairs of a jump or negated leaf value, then a probability index.</param>
    /// <param name="probabilities">The probabilities the tree indexes.</param>
    /// <param name="value">The leaf value to reach.</param>
    /// <exception cref="ArgumentOutOfRangeException">The tree has no such leaf.</exception>
    internal void Tree(ReadOnlySpan<sbyte> tree, ReadOnlySpan<byte> probabilities, int value)
    {
        List<Vp6TestDecision> path = [];
        if (!FindLeaf(tree, probabilities, 0, value, path))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The tree has no such leaf.");
        }

        _decisions.AddRange(path);
    }

    /// <summary>Encodes every decision.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] ToArray()
    {
        var buffer = new byte[_decisions.Count + SlackBytes];
        var writer = new Vp8BoolWriter(buffer);
        foreach (var decision in _decisions)
        {
            writer.Write(decision.One, decision.Probability);
        }

        return buffer.AsSpan(0, writer.Finish()).ToArray();
    }

    /// <summary>Searches the tree for a leaf and records the decisions that reach it.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="probabilities">The probabilities the tree indexes.</param>
    /// <param name="node">The node to search from.</param>
    /// <param name="value">The leaf value.</param>
    /// <param name="path">Receives the decisions.</param>
    /// <returns>Whether the leaf is below the node.</returns>
    private static bool FindLeaf(ReadOnlySpan<sbyte> tree, ReadOnlySpan<byte> probabilities, int node, int value, List<Vp6TestDecision> path)
    {
        if (tree[node] <= 0)
        {
            return -tree[node] == value;
        }

        var probability = probabilities[tree[node + 1]];
        path.Add(new(false, probability));
        if (FindLeaf(tree, probabilities, node + TreeEntryLength, value, path))
        {
            return true;
        }

        path[^1] = new(true, probability);
        if (FindLeaf(tree, probabilities, node + (tree[node] * TreeEntryLength), value, path))
        {
            return true;
        }

        path.RemoveAt(path.Count - 1);
        return false;
    }
}
