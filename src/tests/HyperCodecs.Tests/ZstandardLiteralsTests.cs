// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks the literals section on every header width, every Huffman layout and everything that can go wrong in them.</summary>
public sealed class ZstandardLiteralsTests
{
    /// <summary>The size of the scratch buffer.</summary>
    private const int ScratchLength = 6_000;

    /// <summary>The literal mode of stored bytes.</summary>
    private const int RawMode = 0;

    /// <summary>The literal mode of one repeated byte.</summary>
    private const int RunMode = 1;

    /// <summary>The literal mode of a Huffman stream with a new tree.</summary>
    private const int TreeMode = 2;

    /// <summary>The literal mode of a Huffman stream that reuses the last tree.</summary>
    private const int TreelessMode = 3;

    /// <summary>The bits of the mode and size format.</summary>
    private const int ModeBits = 2;

    /// <summary>The bits of a size in the one-stream header.</summary>
    private const int ShortSizeBits = 10;

    /// <summary>The stored size format of a two-byte header.</summary>
    private const int MediumFormat = 1;

    /// <summary>The stored size format of a three-byte header.</summary>
    private const int LongFormat = 3;

    /// <summary>The number of bits that hold a size in the two-byte header.</summary>
    private const int MediumSizeBits = 12;

    /// <summary>The number of bits that hold a size in the three-byte header.</summary>
    private const int LongSizeBits = 20;

    /// <summary>The number of bits that hold a size in the one-byte header.</summary>
    private const int ShortSizeFieldBits = 5;

    /// <summary>The first size that needs more than the one-byte header.</summary>
    private const int ShortLimit = 32;

    /// <summary>The size of a literal run that needs the two-byte header.</summary>
    private const int MediumLength = 40;

    /// <summary>The size of a literal run that needs the three-byte header.</summary>
    private const int LongLength = 5_000;

    /// <summary>The size of a literal run in the small checks.</summary>
    private const int ShortLength = 5;

    /// <summary>The number of literals in the one-stream sections.</summary>
    private const int OneStreamLiterals = 4;

    /// <summary>The number of literals in the four-stream sections.</summary>
    private const int FourStreamLiterals = 8;

    /// <summary>The number of literals in the section that has bits left over.</summary>
    private const int TwoLiterals = 2;

    /// <summary>The number of bits of the longest symbol stream the checks write.</summary>
    private const int LongStreamBits = 4;

    /// <summary>The number of bits of the shortest symbol stream the checks write.</summary>
    private const int ShortStreamBits = 2;

    /// <summary>Gets the literals the one-stream check expects.</summary>
    private static ReadOnlySpan<byte> OneStreamResult => [1, 0, 1, 1];

    /// <summary>Gets the literals the four-stream check expects.</summary>
    private static ReadOnlySpan<byte> FourStreamResult => [1, 0, 1, 0, 1, 0, 1, 0];

    /// <summary>Gets the literals the treeless check expects.</summary>
    private static ReadOnlySpan<byte> TreelessResult => [0, 1, 0, 0];

    /// <summary>Gets the Huffman tree of two symbols with a one-bit code each, written as direct weights.</summary>
    private static ReadOnlySpan<byte> TwoSymbolTree => [0x80, 0x10];

    /// <summary>Reads stored literals with each header width.</summary>
    /// <param name="length">The number of literals.</param>
    /// <returns>A task that completes after checking the literals.</returns>
    [Test]
    [Arguments(ShortLength)]
    [Arguments(MediumLength)]
    [Arguments(LongLength)]
    public async Task Read_StoredLiterals_ReturnsThem(int length)
    {
        var literals = Enumerable.Range(0, length).Select(static value => (byte)value).ToArray();
        byte[] block = [.. PlainHeader(RawMode, length), .. literals];

        var result = Read(block, ScratchLength);

        await Assert.That(result.SequenceEqual(literals)).IsTrue();
    }

    /// <summary>Reads a run of one repeated byte with each header width.</summary>
    /// <param name="length">The number of literals.</param>
    /// <returns>A task that completes after checking the literals.</returns>
    [Test]
    [Arguments(ShortLength)]
    [Arguments(MediumLength)]
    [Arguments(LongLength)]
    public async Task Read_RunOfOneByte_RepeatsIt(int length)
    {
        byte[] block = [.. PlainHeader(RunMode, length), 0x5A];

        var result = Read(block, ScratchLength);

        await Assert.That(result.Length).IsEqualTo(length);
        await Assert.That(Array.TrueForAll(result, static value => value == 0x5A)).IsTrue();
    }

    /// <summary>Reads Huffman literals made of one stream.</summary>
    /// <returns>A task that completes after checking the literals.</returns>
    [Test]
    public async Task Read_OneHuffmanStream_ReturnsTheSymbols()
    {
        var block = HuffmanBlock(TreeMode, 0, [.. TwoSymbolTree, .. SymbolStream(0b1011)], OneStreamLiterals);

        var result = Read(block, ScratchLength);

        await Assert.That(result.AsSpan().SequenceEqual(OneStreamResult)).IsTrue();
    }

    /// <summary>Reads Huffman literals made of four streams.</summary>
    /// <returns>A task that completes after checking the literals.</returns>
    [Test]
    public async Task Read_FourHuffmanStreams_ReturnsTheSymbols()
    {
        var stream = SymbolStream(0b10);
        byte[] jump = [(byte)stream.Length, 0x00, (byte)stream.Length, 0x00, (byte)stream.Length, 0x00];
        var block = HuffmanBlock(TreeMode, 1, [.. TwoSymbolTree, .. jump, .. stream, .. stream, .. stream, .. stream], FourStreamLiterals);

        var result = Read(block, ScratchLength);

        await Assert.That(result.AsSpan().SequenceEqual(FourStreamResult)).IsTrue();
    }

    /// <summary>Reuses the tree of an earlier section, as a treeless section does.</summary>
    /// <returns>A task that completes after checking the literals.</returns>
    [Test]
    public async Task Read_TreelessSectionAfterATree_ReusesTheTree()
    {
        var first = HuffmanBlock(TreeMode, 0, [.. TwoSymbolTree, .. SymbolStream(0b1011)], OneStreamLiterals);
        var second = HuffmanBlock(TreelessMode, 0, SymbolStream(0b0100), OneStreamLiterals);

        var result = ReadTwice(first, second);

        await Assert.That(result.AsSpan().SequenceEqual(TreelessResult)).IsTrue();
    }

    /// <summary>Rejects sections that break the literals rules.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(LiteralsFault.EmptyBlock)]
    [Arguments(LiteralsFault.TruncatedHeader)]
    [Arguments(LiteralsFault.LargerThanTheScratch)]
    [Arguments(LiteralsFault.PayloadShorterThanTheHeader)]
    [Arguments(LiteralsFault.TreelessWithoutATree)]
    [Arguments(LiteralsFault.JumpTableMissing)]
    [Arguments(LiteralsFault.JumpTableForTooFewLiterals)]
    [Arguments(LiteralsFault.StreamLongerThanTheBlock)]
    [Arguments(LiteralsFault.UnusedBitsInTheStream)]
    public async Task Read_Fault_ThrowsInvalidData(LiteralsFault fault)
    {
        var block = FaultyBlock(fault);
        var scratch = fault == LiteralsFault.LargerThanTheScratch ? ShortLength - 1 : ScratchLength;

        await Assert.That(() => Read(block, scratch)).Throws<InvalidDataException>();
    }

    /// <summary>Writes the header of stored or run-length literals.</summary>
    /// <param name="mode">The literal mode.</param>
    /// <param name="length">The number of literals.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] PlainHeader(int mode, int length)
    {
        if (length < ShortLimit)
        {
            return new LeastSignificantBitWriter().Bits(mode, ModeBits).Bits(0, 1).Bits(length, ShortSizeFieldBits).ToArray();
        }

        return length < LongLength
            ? new LeastSignificantBitWriter().Bits(mode, ModeBits).Bits(MediumFormat, ModeBits).Bits(length, MediumSizeBits).ToArray()
            : new LeastSignificantBitWriter().Bits(mode, ModeBits).Bits(LongFormat, ModeBits).Bits(length, LongSizeBits).ToArray();
    }

    /// <summary>Writes a Huffman literals section with the one-stream or four-stream header of ten-bit sizes.</summary>
    /// <param name="mode">The literal mode.</param>
    /// <param name="format">The size format: zero for one stream, one for four streams.</param>
    /// <param name="payload">The tree and streams.</param>
    /// <param name="regenerated">The number of literals the section expands to.</param>
    /// <returns>The section.</returns>
    private static byte[] HuffmanBlock(int mode, int format, byte[] payload, int regenerated) =>
        [.. new LeastSignificantBitWriter().Bits(mode, ModeBits).Bits(format, ModeBits).Bits(regenerated, ShortSizeBits).Bits(payload.Length, ShortSizeBits).ToArray(), .. payload];

    /// <summary>Writes one backward stream of symbols of the two-symbol tree.</summary>
    /// <param name="symbols">The symbols, four bits at most, the first symbol in the highest bit.</param>
    /// <returns>The stream.</returns>
    private static byte[] SymbolStream(uint symbols) => new ZstandardReverseBitWriter().Bits(symbols, symbols > 0b11 ? LongStreamBits : ShortStreamBits).ToArray();

    /// <summary>Builds a section with one fault.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The section.</returns>
    private static byte[] FaultyBlock(LiteralsFault fault) => fault switch
    {
        LiteralsFault.EmptyBlock => [],
        LiteralsFault.TruncatedHeader => [0x04],
        LiteralsFault.LargerThanTheScratch => [.. PlainHeader(RawMode, ShortLength), .. new byte[ShortLength]],
        LiteralsFault.PayloadShorterThanTheHeader => PlainHeader(RawMode, ShortLength),
        LiteralsFault.TreelessWithoutATree => HuffmanBlock(TreelessMode, 0, SymbolStream(0b1011), OneStreamLiterals),
        LiteralsFault.JumpTableMissing => HuffmanBlock(TreeMode, 1, [.. TwoSymbolTree, 0x00], FourStreamLiterals),
        LiteralsFault.JumpTableForTooFewLiterals => HuffmanBlock(TreeMode, 1, [.. TwoSymbolTree, .. new byte[6], 0x01], 1),
        LiteralsFault.StreamLongerThanTheBlock => HuffmanBlock(TreeMode, 1, [.. TwoSymbolTree, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01], FourStreamLiterals),
        _ => HuffmanBlock(TreeMode, 0, [.. TwoSymbolTree, .. SymbolStream(0b1011)], TwoLiterals),
    };

    /// <summary>Reads one literals section with fresh tables.</summary>
    /// <param name="block">The section.</param>
    /// <param name="scratchLength">The size of the scratch buffer.</param>
    /// <returns>The literals.</returns>
    private static byte[] Read(byte[] block, int scratchLength)
    {
        var depth = 0;
        return ZstandardLiterals.Read(block, new byte[scratchLength], new ushort[ZstandardHuffmanTable.MaximumEntries], ref depth, out _).ToArray();
    }

    /// <summary>Reads two sections that share a Huffman table.</summary>
    /// <param name="first">The first section.</param>
    /// <param name="second">The second section.</param>
    /// <returns>The literals of the second section.</returns>
    private static byte[] ReadTwice(byte[] first, byte[] second)
    {
        var depth = 0;
        var table = new ushort[ZstandardHuffmanTable.MaximumEntries];
        _ = ZstandardLiterals.Read(first, new byte[ScratchLength], table, ref depth, out _).ToArray();
        return ZstandardLiterals.Read(second, new byte[ScratchLength], table, ref depth, out _).ToArray();
    }
}
