// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks the Annex C canonical Huffman decoder at long codes and entropy marker boundaries.</summary>
public sealed class JpegHuffmanLookupTests
{
    /// <summary>The stop marker for a JPEG frame.</summary>
    private const byte EndOfImage = (byte)JpegMarker.EndOfImage;

    /// <summary>The code count bytes plus the table selector.</summary>
    private const int ValuesOffset = JpegHuffman.CodeLengths + 1;

    /// <summary>Checks that two short symbols and a marker can follow an initial lookahead hit.</summary>
    /// <param name="cancellationToken">Cancels the test before decoding.</param>
    /// <returns>The decoded symbols and restart assertions.</returns>
    [Test]
    public async Task Decode_EndsOfRestartIntervals_LeaveMarkersUnread(CancellationToken cancellationToken)
    {
        const int Consumed = 4;
        cancellationToken.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> source = [0x4F, 0xFF, (byte)JpegMarker.DefineRestart0, 0x7F, 0xFF, EndOfImage];
        var table = EveryLength();
        var bits = new JpegEntropyBits(source);
        var first = table.ReadSymbol(ref bits, 0);
        var second = table.ReadSymbol(ref bits, 0);
        var third = table.ReadSymbol(ref bits, 0);
        bits.Restart(0);
        var fourth = table.ReadSymbol(ref bits, 0);
        bits.Finish();
        var bytes = bits.Consumed;

        await Assert.That(first).IsEqualTo(0);
        await Assert.That(second).IsEqualTo(1);
        await Assert.That(third).IsEqualTo(0);
        await Assert.That(fourth).IsEqualTo(0);
        await Assert.That(bytes).IsEqualTo(Consumed);
    }

    /// <summary>Checks that a multi-byte refill still skips only the byte stuffed after FF.</summary>
    /// <param name="token">Cancels the test before reading.</param>
    /// <returns>The recovered bytes and the end marker position.</returns>
    [Test]
    public async Task Read_WordRefill_FollowsStuffedBytesAndRestart(CancellationToken token)
    {
        const int UsedBytes = 10;
        token.ThrowIfCancellationRequested();
        ReadOnlySpan<byte> source = [0x36, 0xE5, 0x28, 0x90, 0xFF, 0, 0x44, 0xFF, (byte)JpegMarker.DefineRestart0, 0xFE, 0xFF, EndOfImage];
        var bits = new JpegEntropyBits(source);
        var peek = bits.PeekByte();
        Span<byte> actual = stackalloc byte[0x07];
        for (var index = 0; index < actual.Length - 1; index++)
        {
            actual[index] = (byte)bits.Read(JpegEntropyBits.ByteBits);
        }

        bits.Restart(0);
        actual[^1] = (byte)bits.Read(JpegEntropyBits.ByteBits);
        bits.Finish();
        var consumed = bits.Consumed;
        var decoded = Convert.ToHexString(actual);

        await Assert.That(peek).IsEqualTo(0x36);
        await Assert.That(decoded).IsEqualTo("36E52890FF44FE");
        await Assert.That(consumed).IsEqualTo(UsedBytes);
    }

    /// <summary>Checks that a replacement table cannot return a stale lookup entry.</summary>
    /// <param name="cancellationToken">Cancels the test before decoding.</param>
    /// <returns>The retained code and exact consumed length assertions.</returns>
    [Test]
    public async Task Decode_RedefinedTable_ClearsOldPrefixEntries(CancellationToken cancellationToken)
    {
        const int LongLength = JpegEntropyBits.ByteBits + 1;
        const byte Replacement = 0x81;
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> definition = stackalloc byte[ValuesOffset + 1];
        definition.Clear();
        definition[LongLength] = 1;
        definition[ValuesOffset] = Replacement;
        var table = EveryLength().Define(definition, 0);
        var bits = new JpegEntropyBits([0x00, 0x7F, 0xFF, EndOfImage]);
        var result = table.ReadSymbol(ref bits, 0);
        bits.Finish();
        var bytes = bits.Consumed;

        await Assert.That(result).IsEqualTo(Replacement);
        await Assert.That(bytes).IsEqualTo(sizeof(ushort));
    }

    /// <summary>Checks that byte-wide lookahead does not make surplus entropy look like padding.</summary>
    /// <param name="cancellationToken">Cancels the test before decoding.</param>
    /// <returns>The padding rejection assertion.</returns>
    [Test]
    public async Task Decode_PrefetchedExtraEntropyByte_RejectsPadding(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(DecodeExtraEntropy).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the next marker is validated after reading a symbol at an interval boundary.</summary>
    /// <param name="cancellationToken">Cancels the test before decoding.</param>
    /// <returns>The restart sequence rejection assertion.</returns>
    [Test]
    public async Task Decode_WrongRestartIndex_RejectsMarker(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Assert.That(DecodeWrongRestart).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a malformed or disallowed replacement cannot install a prefix table.</summary>
    /// <param name="length">The available DHT bytes.</param>
    /// <param name="shortCodes">The number of one-bit codes.</param>
    /// <param name="protectedTable">Whether the container owns this table.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The table rejection assertion.</returns>
    [Test]
    [Arguments(1, (byte)1, false)]
    [Arguments(ValuesOffset + 1, (byte)1, true)]
    [Arguments(ValuesOffset + 2, (byte)2, false)]
    public async Task Define_InvalidReplacement_RejectsTable(int length, byte shortCodes, bool protectedTable, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var definition = new byte[ValuesOffset + shortCodes];
        definition[1] = shortCodes;
        await Assert.That(() => DefineReplacement(definition.AsSpan(0, length), protectedTable)).Throws<InvalidDataException>();
    }

    /// <summary>Encodes arbitrary sequences of canonical lengths and checks exact symbol and byte consumption.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    public void Decode_GeneratedCanonicalSymbols_PreserveAllLengths(CancellationToken cancellationToken)
    {
        const int Cases = 200;
        const int MaximumSymbols = 180;
        Gen.Int[0, JpegHuffman.CodeLengths - 1].Array[1, MaximumSymbols]
            .Sample(sequence => CheckSequence(sequence, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Builds the Annex C table with codewords 0, 10, 110 and so on through sixteen bits.</summary>
    /// <returns>The active Huffman table at selector zero.</returns>
    private static JpegHuffmanTables EveryLength()
    {
        var definition = new byte[ValuesOffset + JpegHuffman.CodeLengths];
        definition.AsSpan(1, JpegHuffman.CodeLengths).Fill(1);
        for (var index = 0; index < JpegHuffman.CodeLengths; index++)
        {
            definition[ValuesOffset + index] = (byte)index;
        }

        var table = new JpegHuffmanTables(new JpegHuffmanRange[JpegHuffman.CodeLengths], new byte[JpegHuffman.SymbolsPerTable], new ushort[JpegHuffman.PrefixEntries], 0);
        return table.Define(definition, 0);
    }

    /// <summary>Verifies a generated sequence across bit, byte, stuffing and marker boundaries.</summary>
    /// <param name="sequence">The expected symbols in stream order.</param>
    /// <param name="cancellationToken">Cancels the round trip.</param>
    /// <returns>Whether all symbols and the marker boundary match.</returns>
    private static bool CheckSequence(int[] sequence, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = new ArrayBufferWriter<byte>();
        Span<byte> scratch = stackalloc byte[JpegEncoderScan.EntropyBufferBytes];
        var writer = new JpegEntropyWriter<IBufferWriter<byte>>(destination, scratch);
        foreach (var symbol in sequence)
        {
            var length = symbol + 1;
            writer.WriteBits((1U << length) - sizeof(ushort), length);
        }

        writer.Finish();
        var bytes = destination.WrittenCount;
        JpegEncoderMarkers.WriteEnd(destination);
        var table = EveryLength();
        var bits = new JpegEntropyBits(destination.WrittenSpan);
        foreach (var symbol in sequence)
        {
            if (table.ReadSymbol(ref bits, 0) != symbol)
            {
                return false;
            }
        }

        bits.Finish();
        return bits.Consumed == bytes;
    }

    /// <summary>Attempts to consume padding after two codewords and a surplus stuffed byte.</summary>
    private static void DecodeExtraEntropy()
    {
        var table = EveryLength();
        var bits = new JpegEntropyBits([0x3F, 0xFF, 0x00, 0xFF, EndOfImage]);
        _ = table.ReadSymbol(ref bits, 0);
        _ = table.ReadSymbol(ref bits, 0);
        bits.Finish();
    }

    /// <summary>Decodes a short symbol before a restart marker that is not RST0.</summary>
    private static void DecodeWrongRestart()
    {
        var table = EveryLength();
        var bits = new JpegEntropyBits([0x7F, 0xFF, (byte)JpegMarker.DefineRestart0 + 1]);
        _ = table.ReadSymbol(ref bits, 0);
        bits.Restart(0);
    }

    /// <summary>Attempts to replace the first table with the specified definition.</summary>
    /// <param name="definition">The replacement DHT payload.</param>
    /// <param name="protectedTable">Whether the table is defined by the surrounding container.</param>
    private static void DefineReplacement(ReadOnlySpan<byte> definition, bool protectedTable) => _ = EveryLength().Define(definition, protectedTable ? 1 : 0);
}
