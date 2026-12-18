// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Vp6;

/// <summary>A Huffman code built from the node probabilities of a VP6 decision tree (sections 7.2.1, 13.1 and 13.3.3.2).</summary>
/// <remarks>
/// The specification builds the code by repeatedly joining the two least likely nodes. The reference decoder breaks ties by
/// placing a joined node before equal leaves and sorts equal leaves by descending symbol; the same rules are used here so the
/// codes match bit for bit.
/// </remarks>
internal sealed class Vp6HuffmanTree
{
    /// <summary>The symbol of a node that joins two others.</summary>
    private const short JoinedNode = -1;

    /// <summary>The number of tree nodes kept per symbol: the leaf and one joined node, and the pair a join consumes.</summary>
    private const int NodesPerSymbol = 2;

    /// <summary>The weight of the root of the decision tree.</summary>
    private const int RootWeight = 256;

    /// <summary>The probability scale in bits.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>The largest probability.</summary>
    private const int MaximumProbability = 255;

    /// <summary>The weight of each node.</summary>
    private readonly uint[] _weights;

    /// <summary>The symbol of each leaf, or <see cref="JoinedNode"/>.</summary>
    private readonly short[] _symbols;

    /// <summary>The index of the zero branch of each joined node; the one branch follows it.</summary>
    private readonly short[] _children;

    /// <summary>The number of symbols.</summary>
    private readonly int _size;

    /// <summary>Initializes a new instance of the <see cref="Vp6HuffmanTree"/> class.</summary>
    /// <param name="size">The number of symbols.</param>
    internal Vp6HuffmanTree(int size)
    {
        _size = size;
        _weights = new uint[size * NodesPerSymbol];
        _symbols = new short[size * NodesPerSymbol];
        _children = new short[size * NodesPerSymbol];
    }

    /// <summary>Builds the code from the probabilities of a decision tree.</summary>
    /// <param name="probabilities">The probability of the zero branch at each decision.</param>
    /// <param name="branches">For each decision, where its zero and one branches lead: a symbol, or <c>size</c> plus a decision index.</param>
    internal void Build(scoped ReadOnlySpan<byte> probabilities, scoped ReadOnlySpan<byte> branches)
    {
        var weights = _weights.AsSpan();
        var innerWeights = weights[_size..];
        innerWeights[0] = RootWeight;
        for (var decision = 0; decision < _size - 1; decision++)
        {
            var weight = innerWeights[decision];
            var probability = (uint)probabilities[decision];
            weights[branches[NodesPerSymbol * decision]] = AtLeastOne((weight * probability) >> ProbabilityBits);
            weights[branches[(NodesPerSymbol * decision) + 1]] = AtLeastOne((weight * (MaximumProbability - probability)) >> ProbabilityBits);
        }

        SortLeaves();
        Join();
    }

    /// <summary>Reads one symbol.</summary>
    /// <param name="bits">The Huffman-coded partition.</param>
    /// <returns>The symbol.</returns>
    internal int Read(ref MostSignificantBitReader bits)
    {
        var node = (NodesPerSymbol * _size) - NodesPerSymbol;
        while (_symbols[node] == JoinedNode)
        {
            node = _children[node] + (bits.ReadBit() ? 1 : 0);
        }

        return _symbols[node];
    }

    /// <summary>Keeps a branch weight from reaching zero.</summary>
    /// <param name="weight">The weight.</param>
    /// <returns>The weight, or one in place of zero.</returns>
    private static uint AtLeastOne(uint weight) => weight == 0 ? 1U : weight;

    /// <summary>Orders the leaves by ascending weight, then descending symbol.</summary>
    private void SortLeaves()
    {
        for (var index = 0; index < _size; index++)
        {
            var weight = _weights[index];
            var symbol = (short)index;
            var position = index;
            while (position > 0 && (_weights[position - 1] > weight || (_weights[position - 1] == weight && _symbols[position - 1] < symbol)))
            {
                _weights[position] = _weights[position - 1];
                _symbols[position] = _symbols[position - 1];
                position--;
            }

            _weights[position] = weight;
            _symbols[position] = symbol;
        }
    }

    /// <summary>Joins the two lightest nodes until one root remains, inserting each joined node before nodes of equal weight.</summary>
    private void Join()
    {
        var count = _size;
        var last = (NodesPerSymbol * _size) - 1;
        _weights[last] = 0;
        for (var lightest = 0; lightest < last; lightest += NodesPerSymbol)
        {
            var weight = _weights[lightest] + _weights[lightest + 1];
            var position = count;
            while (position > lightest + NodesPerSymbol && weight <= _weights[position - 1])
            {
                _weights[position] = _weights[position - 1];
                _symbols[position] = _symbols[position - 1];
                _children[position] = _children[position - 1];
                position--;
            }

            _weights[position] = weight;
            _symbols[position] = JoinedNode;
            _children[position] = (short)lightest;
            count++;
        }
    }
}
