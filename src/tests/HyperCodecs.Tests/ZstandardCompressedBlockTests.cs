// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks a compressed block on its sequence count, its sequences and everything that can go wrong in them.</summary>
public sealed class ZstandardCompressedBlockTests
{
    /// <summary>The literal length code for one literal.</summary>
    private const byte OneLiteralCode = 1;

    /// <summary>The offset code that carries two extra bits.</summary>
    private const byte TwoBitOffsetCode = 2;

    /// <summary>The offset code that stands for a repeat of the last offset.</summary>
    private const byte RepeatOffsetCode = 0;

    /// <summary>The match length code for the shortest match, three bytes.</summary>
    private const byte ShortestMatchCode = 0;

    /// <summary>The number of bits that choose a distance.</summary>
    private const int DistanceBits = 2;

    /// <summary>The extra bits that give a distance of two bytes with the offset code of two bits.</summary>
    private const uint DistanceTwoExtra = 0b01;

    /// <summary>The number of history bytes before the block.</summary>
    private const int HistoryLength = 4;

    /// <summary>The window the blocks allow.</summary>
    private const ulong Window = 1_000;

    /// <summary>The size of the output the checks decode into.</summary>
    private const int OutputLength = 32;

    /// <summary>The bits that no sequence uses.</summary>
    private const int UnusedBits = 3;

    /// <summary>The count of sequences that does not fit in one byte.</summary>
    private const int TwoHundred = 200;

    /// <summary>The first count byte of a two-byte count of one sequence.</summary>
    private const byte TwoByteCountOne = 0x80;

    /// <summary>The count byte that starts a three-byte count.</summary>
    private const byte ThreeByteCount = 0xFF;

    /// <summary>The low byte of a count of 200 in two bytes.</summary>
    private const byte TwoHundredLow = 0xC8;

    /// <summary>Gets the stored literals of the checks.</summary>
    private static ReadOnlySpan<byte> Literals => "ab"u8;

    /// <summary>Gets the history before the block.</summary>
    private static ReadOnlySpan<byte> History => "wxyz"u8;

    /// <summary>Decodes a block with one sequence that copies three bytes from two bytes back.</summary>
    /// <param name="count">The count bytes, one byte or the start of an extended count.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    [Arguments(new byte[] { 0x01 })]
    [Arguments(new byte[] { TwoByteCountOne, 0x01 })]
    public async Task Decode_OneSequence_CopiesTheLiteralAndTheMatch(byte[] count)
    {
        var stream = new ZstandardReverseBitWriter().Bits(DistanceTwoExtra, DistanceBits).ToArray();
        byte[] payload = [.. ZstandardTestFrames.RawLiterals(Literals.ToArray()), .. Sequences(count, stream)];
        var output = new byte[OutputLength];
        History.CopyTo(output);

        var end = Decode(payload, output, OutputLength);

        await Assert.That(output.AsSpan(0, end).SequenceEqual("wxyzazazb"u8)).IsTrue();
    }

    /// <summary>Decodes a block that repeats the last offset.</summary>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_RepeatedOffset_CopiesFromTheLastOffset()
    {
        var literals = ZstandardTestFrames.RawLiterals(Literals.ToArray());
        var stream = new ZstandardReverseBitWriter().ToArray();
        var payload = ZstandardTestFrames.CompressedPayload(literals, 1, OneLiteralCode, RepeatOffsetCode, ShortestMatchCode, stream);
        var output = new byte[OutputLength];
        History.CopyTo(output);

        var end = Decode(payload, output, OutputLength);

        await Assert.That(output.AsSpan(0, end).SequenceEqual("wxyzaaaab"u8)).IsTrue();
    }

    /// <summary>Rejects blocks that break the sequence section rules.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(BlockFault.TrailingBytesWithoutSequences)]
    [Arguments(BlockFault.LiteralsLargerThanTheOutput)]
    [Arguments(BlockFault.MissingSequenceCount)]
    [Arguments(BlockFault.TruncatedTwoByteCount)]
    [Arguments(BlockFault.TruncatedThreeByteCount)]
    [Arguments(BlockFault.TooManySequences)]
    [Arguments(BlockFault.TooManyForAThreeByteCount)]
    [Arguments(BlockFault.UnusedBitsAfterTheLastSequence)]
    public async Task Decode_Fault_ThrowsInvalidData(BlockFault fault)
    {
        var payload = FaultyPayload(fault);
        var output = new byte[OutputLength];
        History.CopyTo(output);
        var end = fault == BlockFault.LiteralsLargerThanTheOutput ? HistoryLength + 1 : OutputLength;

        await Assert.That(() => Decode(payload, output, end)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a payload with one fault.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns>The payload.</returns>
    private static byte[] FaultyPayload(BlockFault fault)
    {
        var literals = ZstandardTestFrames.RawLiterals(Literals.ToArray());
        var distance = new ZstandardReverseBitWriter().Bits(DistanceTwoExtra, DistanceBits);
        return fault switch
        {
            BlockFault.TrailingBytesWithoutSequences => [.. literals, 0x00, 0x00],
            BlockFault.LiteralsLargerThanTheOutput => [.. literals, 0x00],
            BlockFault.MissingSequenceCount => literals,
            BlockFault.TruncatedTwoByteCount => [.. literals, TwoByteCountOne],
            BlockFault.TruncatedThreeByteCount => [.. literals, ThreeByteCount, 0x00],
            BlockFault.TooManySequences => [.. literals, .. Sequences([TwoByteCountOne, TwoHundredLow], distance.ToArray())],
            BlockFault.TooManyForAThreeByteCount => [.. literals, .. Sequences([ThreeByteCount, 0x00, 0x00], distance.ToArray())],
            _ => ZstandardTestFrames.CompressedPayload(literals, 1, OneLiteralCode, TwoBitOffsetCode, ShortestMatchCode, distance.Bits(0, UnusedBits).ToArray()),
        };
    }

    /// <summary>Writes a sequences section of the run-length tables of these checks.</summary>
    /// <param name="count">The count bytes.</param>
    /// <param name="stream">The bitstream of extra bits.</param>
    /// <returns>The section.</returns>
    private static byte[] Sequences(byte[] count, byte[] stream) =>
        [.. count, ZstandardTestFrames.RunLengthModes, OneLiteralCode, TwoBitOffsetCode, ShortestMatchCode, .. stream];

    /// <summary>Decodes a block after the history.</summary>
    /// <param name="payload">The block payload.</param>
    /// <param name="output">The output with its history.</param>
    /// <param name="end">The end of the output the block may fill.</param>
    /// <returns>The output position after the block.</returns>
    private static int Decode(byte[] payload, byte[] output, int end)
    {
        var literalStorage = new byte[OutputLength];
        var prefixTable = new ushort[ZstandardHuffmanTable.MaximumEntries];
        var sequenceEntries = new ZstandardFiniteStateEntry[ZstandardSequenceTables.TotalEntries];
        var block = new ZstandardCompressedBlock(literalStorage, prefixTable, sequenceEntries);
        return block.Decode(payload, output, new(HistoryLength, end, Window), CancellationToken.None);
    }
}
