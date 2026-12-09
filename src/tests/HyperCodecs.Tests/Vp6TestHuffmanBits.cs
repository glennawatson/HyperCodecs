// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HyperCodecs.Bits;
using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Collects the bits of a VP6 Huffman coefficient partition, finding each code by searching the decoder's own tree.</summary>
internal sealed class Vp6TestHuffmanBits
{
    /// <summary>The longest code searched for.</summary>
    private const int LongestCode = 16;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits written so far.</summary>
    private readonly List<bool> _bits = [];

    /// <summary>The codes found so far, by tree and symbol.</summary>
    private readonly Dictionary<Vp6HuffmanTree, Dictionary<int, int>> _codes = [];

    /// <summary>Writes an unsigned value, most significant bit first.</summary>
    /// <param name="value">The value.</param>
    /// <param name="count">The number of bits.</param>
    internal void Write(int value, int count)
    {
        for (var bit = count - 1; bit >= 0; bit--)
        {
            _bits.Add(((value >> bit) & 1) != 0);
        }
    }

    /// <summary>Writes the code of a symbol.</summary>
    /// <param name="tree">The decoder's tree.</param>
    /// <param name="symbol">The symbol.</param>
    internal void WriteCode(Vp6HuffmanTree tree, int symbol)
    {
        ref var codes = ref CollectionsMarshal.GetValueRefOrAddDefault(_codes, tree, out _);
        codes ??= [];
        ref var packed = ref CollectionsMarshal.GetValueRefOrAddDefault(codes, symbol, out var known);
        if (!known)
        {
            packed = FindCode(tree, symbol);
        }

        Write(packed >> ByteBits, packed & byte.MaxValue);
    }

    /// <summary>Packs the bits into bytes, most significant first.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] ToArray()
    {
        var bytes = new byte[(_bits.Count + ByteBits - 1) / ByteBits];
        for (var index = 0; index < _bits.Count; index++)
        {
            if (_bits[index])
            {
                bytes[index / ByteBits] |= (byte)(0x80 >> (index % ByteBits));
            }
        }

        return bytes;
    }

    /// <summary>Finds the shortest bit string the tree reads as a symbol.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="symbol">The symbol.</param>
    /// <returns>The code shifted left by eight, plus its length.</returns>
    /// <exception cref="InvalidOperationException">The tree has no code for the symbol.</exception>
    private static int FindCode(Vp6HuffmanTree tree, int symbol)
    {
        Span<byte> buffer = stackalloc byte[sizeof(uint)];
        for (var length = 1; length <= LongestCode; length++)
        {
            for (var code = 0; code < 1 << length; code++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)code << ((sizeof(uint) * ByteBits) - length));
                var reader = new MostSignificantBitReader(buffer);
                if (tree.Read(ref reader) == symbol && reader.BitPosition == length)
                {
                    return (code << ByteBits) | length;
                }
            }
        }

        throw new InvalidOperationException("The tree has no code for the symbol.");
    }
}
