// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the Huffman tree description and the literal streams it decodes, and every way they can be damaged.</summary>
public sealed class ZstandardHuffmanTableTests
{
    /// <summary>The accuracy of the weight table in the long weight check.</summary>
    private const int WeightAccuracy = 5;

    /// <summary>The probability of each of the two weights in that table.</summary>
    private const short HalfProbability = 16;

    /// <summary>The number of data bytes after the description in the long weight check.</summary>
    private const int LongStreamBytes = 40;

    /// <summary>The bits that one literal in the check takes.</summary>
    private const int LiteralBits = 1;

    /// <summary>The number of symbols that a literal in the check can be.</summary>
    private const int Literals = 2;

    /// <summary>The number of literals decoded in the first check.</summary>
    private const int FourLiterals = 4;

    /// <summary>Gets the literals of the first check.</summary>
    private static ReadOnlySpan<byte> Expected => [0, 1, 1, 0];

    /// <summary>Reads a tree of direct weights and decodes literals with it.</summary>
    /// <returns>A task that completes after checking the literals.</returns>
    [Test]
    public async Task Decode_TwoSymbolTree_ReturnsTheSymbols()
    {
        var table = new ushort[ZstandardHuffmanTable.MaximumEntries];
        var consumed = ZstandardHuffmanTable.Read([0x80, 0x10], table, out var depth);
        var output = new byte[FourLiterals];

        ZstandardHuffmanTable.Decode(new ZstandardReverseBitWriter().Bits(0b0110, FourLiterals).ToArray(), output, table, depth);

        await Assert.That(consumed).IsEqualTo(Literals);
        await Assert.That(depth).IsEqualTo(LiteralBits);
        await Assert.That(output.AsSpan().SequenceEqual(Expected)).IsTrue();
    }

    /// <summary>Rejects a stream that holds more bits than its literals use.</summary>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_UnusedBits_ThrowsInvalidData() =>
        await Assert.That(static () => DecodeOneOfTwo()).Throws<InvalidDataException>();

    /// <summary>Rejects tree descriptions that are missing, truncated, too heavy or do not fill a power of two.</summary>
    /// <param name="description">The description bytes.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(new byte[0])]
    [Arguments(new byte[] { 0x82, 0x11 })]
    [Arguments(new byte[] { 0x00 })]
    [Arguments(new byte[] { 0x05, 0x00 })]
    [Arguments(new byte[] { 0x81, 0xC1 })]
    [Arguments(new byte[] { 0x80, 0x00 })]
    [Arguments(new byte[] { 0x81, 0xBB })]
    [Arguments(new byte[] { 0x81, 0x31 })]
    public async Task Read_BadTree_ThrowsInvalidData(byte[] description) =>
        await Assert.That(() => ReadTree(description)).Throws<InvalidDataException>();

    /// <summary>Rejects a weight stream that never ends within the weights a tree can have.</summary>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Read_WeightsThatNeverEnd_ThrowsInvalidData()
    {
        var description = ZstandardDescriptionWriter.Write(WeightAccuracy, [HalfProbability, HalfProbability]);
        var stream = Enumerable.Repeat(byte.MaxValue, LongStreamBytes).ToArray();
        byte[] tree = [(byte)(description.Length + stream.Length), .. description, .. stream];

        await Assert.That(() => ReadTree(tree)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a tree and discards the table.</summary>
    /// <param name="description">The description bytes.</param>
    private static void ReadTree(byte[] description) =>
        _ = ZstandardHuffmanTable.Read(description, new ushort[ZstandardHuffmanTable.MaximumEntries], out _);

    /// <summary>Decodes a stream that holds one more literal than is asked for.</summary>
    private static void DecodeOneOfTwo()
    {
        var table = new ushort[ZstandardHuffmanTable.MaximumEntries];
        _ = ZstandardHuffmanTable.Read([0x80, 0x10], table, out var depth);
        ZstandardHuffmanTable.Decode(new ZstandardReverseBitWriter().Bits(0b01, Literals).ToArray(), new byte[LiteralBits], table, depth);
    }
}
