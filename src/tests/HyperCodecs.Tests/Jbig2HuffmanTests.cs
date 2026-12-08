// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks canonical Huffman tables and independently calculated pixels from synthetic JBIG2 text.</summary>
public sealed class Jbig2HuffmanTests
{
    /// <summary>The width of the synthetic text page in pixels.</summary>
    private const int Width = 8;

    /// <summary>The height of the synthetic text page in pixels.</summary>
    private const int Height = 2;

    /// <summary>The number of red-green-blue-alpha bytes per pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The number of generated numeric suffixes checked by the property.</summary>
    private const int Samples = 96;

    /// <summary>The last value in table A's sixteen-bit normal range.</summary>
    private const int LastNormalValue = 65_807;

    /// <summary>The length of the synthetic long canonical prefix.</summary>
    private const byte LongPrefix = 50;

    /// <summary>The number of bytes holding the synthetic long canonical prefix.</summary>
    private const int LongPrefixBytes = 7;

    /// <summary>The final run code in the symbol prefix table.</summary>
    private const int LongRunCode = 34;

    /// <summary>The page segment header and payload for an opaque white 8 by 2 page.</summary>
    private const string WhitePage = "000000013000010000001300000008000000020000000000000000010000";

    /// <summary>Two diagonal glyphs packed side by side as the collective rows 1001 and 0110.</summary>
    private const string StandardDictionary = "000000030001010000001100010000000200000002B3F00090600080";

    /// <summary>A custom height table and dictionary, both associated with page zero.</summary>
    private const string GlobalDefinitions =
        "000000023501000000000A00000000020000000380"
        + "000000030021020000000010000D000000020000000267E090600080";

    /// <summary>The arithmetic-independent text region header, symbol code lengths and instance positions.</summary>
    private const string TextRegion =
        "00000004062003010000002E"
        + "0000000800000002000000000000000000"
        + "0011000000000002"
        + "010000000000000000000000000000000000"
        + "000D50";

    /// <summary>Checks placement of two opposite diagonal glyphs, using a standard or custom height delta table.</summary>
    /// <param name="customHeight">Whether to use a type-53 table for the height class delta.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_StandardOrCodedHuffmanDictionary_PlacesSymbols(bool customHeight, CancellationToken cancellationToken)
    {
        var source = BuildPage(customHeight);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = Jbig2Images.DecodeEmbedded(source, 1, output, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(ExpectedPixels(size))).IsTrue();
    }

    /// <summary>Checks a Huffman text region whose default pixel is black.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeEmbeddedBilevel_BlackDefaultTextRegion_FillsTheRegionBlack(CancellationToken cancellationToken)
    {
        var black = TextRegion.Replace("0011000000000002", "0211000000000002", StringComparison.Ordinal);
        var page = Convert.FromHexString(WhitePage + StandardDictionary + black);
        var output = new byte[Height];
        await Assert.That(Jbig2Images.DecodeEmbeddedBilevel(page, [], 1, output, cancellationToken)).IsEqualTo(new(Width, Height));
        await Assert.That(output).IsEquivalentTo(new byte[Height]);
    }

    /// <summary>Checks a global dictionary's reference to a global custom Huffman table.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed PDF sample and missing-global assertions.</returns>
    [Test]
    public async Task DecodeEmbeddedBilevel_SeparateGlobalDictionaryAndTable_ResolvesBothSources(CancellationToken cancellationToken)
    {
        var page = Convert.FromHexString(WhitePage + TextRegion);
        var shared = Convert.FromHexString(GlobalDefinitions);
        var output = new byte[Height];
        await Assert.That(Jbig2Images.DecodeEmbeddedBilevel(page, shared, 1, output, cancellationToken)).IsEqualTo(new(Width, Height));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("77AF");
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(page, [], 1, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the custom first-coordinate selector on an unrefined Huffman text segment.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CustomHuffmanTextTable_PlacesSymbols(CancellationToken cancellationToken)
    {
        // The custom table replaces the nine-bit encoding of first S = 0 with one zero bit.
        const string firstTable = "000000023501010000000A00000000000000000180";
        const string customText =
            "0000000406400302010000002D"
            + "0000000800000002000000000000000000"
            + "0011000300000002"
            + "010000000000000000000000000000000000"
            + "0D50";
        var source = Convert.FromHexString(WhitePage + firstTable + StandardDictionary + customText);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(Jbig2Images.DecodeEmbedded(source, 1, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(ExpectedPixels(size))).IsTrue();
    }

    /// <summary>Checks that a known-length white doubly modified read collective bitmap needs no end-of-block marker.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HuffmanDictionaryWithModifiedModifiedReadCollectiveBitmap_PlacesWhiteSymbols(CancellationToken cancellationToken)
    {
        // C0 encodes two all-white rows as two vertical-zero codes and byte padding.
        const string modifiedModifiedReadDictionary = "000000030001010000001000010000000200000002B3F080C00080";
        var source = Convert.FromHexString(WhitePage + modifiedModifiedReadDictionary + TextRegion);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(Jbig2Images.DecodeEmbedded(source, 1, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Checks symbol ordering and ownership when two text regions reuse an original dictionary and a re-export.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The composed PDF sample assertion.</returns>
    [Test]
    public async Task Decode_ReexportedHuffmanSymbolsAcrossRegions_PreservesBothIdentifierOrders(CancellationToken token)
    {
        const string Reexport = "00000004002303010000000C000100000002000000000080";
        const string TwoDictionariesText =
            "0000000506470304010000002E"
            + "0000000800000002000000000000000000"
            + "0011000000000002"
            + "001000000000000000000000000000000000";
        const int RegionNumberOffset = sizeof(uint) - 1;
        const int AppendBytes = 3;
        const int RepeatedRegion = 6;
        const int PositionBits = 11;
        const int IdentifierBits = 2;
        const int DeltaBits = 5;
        const uint DeltaTwo = 0b11010;
        const uint LastSymbol = 0b11;
        Span<byte> encoded = stackalloc byte[AppendBytes];
        var writer = new MostSignificantBitWriter(encoded);
        writer.Write(0, PositionBits);
        writer.Write(0, IdentifierBits);
        writer.Write(DeltaTwo, DeltaBits);
        writer.Write(LastSymbol, IdentifierBits);
        writer.Write(1, IdentifierBits);
        _ = writer.Complete();
        byte[] firstRegion = [.. Convert.FromHexString(TwoDictionariesText), .. writer.WrittenSpan];
        var repeat = firstRegion.ToArray();
        repeat[RegionNumberOffset] = RepeatedRegion;
        byte[] page = [.. Convert.FromHexString(WhitePage + StandardDictionary + Reexport), .. firstRegion, .. repeat];
        var output = new byte[Height];
        Jbig2Images.DecodeEmbeddedBilevel(page, [], new ImageSize(Width, Height), output, token);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("77AF");
    }

    /// <summary>Checks the pooled code buffers using a long run of unassigned symbol identifiers.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The selected high identifier's pixel assertion.</returns>
    [Test]
    public async Task Decode_ManyUnusedHuffmanSymbols_SelectsTheAssignedHighIdentifier(CancellationToken token)
    {
        const int SymbolCount = 129;
        const int CountBits = 7;
        const uint ZeroLengthSuffix = 116;
        const int InitialPositionBits = 11;
        const int BufferSize = 32;
        const byte BlackSample = 0x80;
        Span<byte> encoded = stackalloc byte[BufferSize];
        var writer = new MostSignificantBitWriter(encoded);
        WriteRunTable(ref writer, 1, LongRunCode);

        writer.Write(0, 1);
        writer.Write(1, 1);
        writer.Write(ZeroLengthSuffix, CountBits);
        writer.Write(0, 1);
        _ = writer.Complete();
        writer.Write(0, InitialPositionBits);
        writer.Write(1, 1);
        writer.Write(1, sizeof(ushort));
        _ = writer.Complete();

        var size = new ImageSize(1, 1);
        var symbols = new SymbolBitmap[SymbolCount];
        symbols[^1] = new(size, [BlackSample], 1);
        var settings = new TextSettings(size, 1, 1, false, false, false, 0, false, 0, null);
        var result = HuffmanTextRegions.Decode(writer.WrittenSpan, new(size, 0, 0, 0, 0), settings, 0, symbols, [], token);
        try
        {
            await Assert.That(result.Pixels[0]).IsEqualTo(BlackSample);
        }
        finally
        {
            result.Release();
        }
    }

    /// <summary>Checks a previous-length run and a short run of unassigned symbols in the same table.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The assigned counts and stable order assertions.</returns>
    [Test]
    public async Task ReadSymbolLengths_RepeatAndShortZeroRun_OrdersTheAssignedSymbols(CancellationToken token)
    {
        const int SymbolCount = 7;
        const int AssignedCount = 4;
        const int LiteralLength = 3;
        const int RepeatPrevious = 32;
        const int ShortZero = 33;
        const int BufferSize = 24;
        const int RepeatBits = 2;
        const int ZeroBits = 3;
        Span<byte> encoded = stackalloc byte[BufferSize];
        var writer = new MostSignificantBitWriter(encoded);
        const int RunBits = 4;
        for (var run = 0; run <= LongRunCode; run++)
        {
            writer.Write(run is LiteralLength or RepeatPrevious or ShortZero ? (uint)RepeatBits : 0U, RunBits);
        }

        writer.Write(0, RepeatBits);
        writer.Write(1, RepeatBits);
        writer.Write(0, RepeatBits);
        writer.Write(sizeof(ushort), RepeatBits);
        writer.Write(0, ZeroBits);
        _ = writer.Complete();
        var reader = new MostSignificantBitReader(writer.WrittenSpan);
        Span<int> counts = stackalloc int[HuffmanSymbolCodes.LengthSlots];
        Span<int> codes = stackalloc int[SymbolCount];
        var assigned = HuffmanSymbolCodes.Read(ref reader, counts, codes, token);
        const int Last = AssignedCount - 1;
        var count = counts[LiteralLength];
        var lastIdentifier = codes[Last];
        await Assert.That(assigned).IsEqualTo(AssignedCount);
        await Assert.That(count).IsEqualTo(AssignedCount);
        await Assert.That(lastIdentifier).IsEqualTo(Last);
    }

    /// <summary>Rejects a repeat without a preceding length and a zero run that exceeds the symbol count.</summary>
    /// <param name="run">The only assigned run code.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The invalid-run assertion.</returns>
    [Test]
    [Arguments(32)]
    [Arguments(33)]
    public async Task ReadSymbolLengths_InvalidRun_RejectsTheTable(int run, CancellationToken token)
    {
        const int BufferSize = 24;
        const int RunAndSuffixBits = 4;
        var encoded = new byte[BufferSize];
        var writer = new MostSignificantBitWriter(encoded);
        WriteRunTable(ref writer, run, -1);
        writer.Write(0, RunAndSuffixBits);
        var length = writer.Complete();
        await Assert.That(() => DecodeOneSymbolLength(encoded.AsSpan(0, length), token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks normal, lower open-ended and out-of-band lines in an original coded table.</summary>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CodedTable_DecodesSignedRangeAndEscape(CancellationToken cancellationToken)
    {
        // Normal prefix 0 covers -2 to -1. Prefix 10 counts down from -3, and 11 is out of band.
        byte[] encoded = [0x03, 0xFF, 0xFF, 0xFF, 0xFE, 0, 0, 0, 0, 0x71, 0];
        var table = CodedHuffmanTables.Rent(encoded, cancellationToken);
        try
        {
            var normal = new MostSignificantBitReader([0x10]);
            var lower = new MostSignificantBitReader([0x80, 0, 0, 0, 0]);
            var escape = new MostSignificantBitReader([0xC0]);
            var first = table.Read(ref normal);
            var second = table.Read(ref normal);
            var third = table.Read(ref lower);
            var end = table.Read(ref escape);
            const int FirstValue = -2;
            const int LowerValue = -3;
            await Assert.That(first).IsEqualTo(FirstValue);
            await Assert.That(second).IsEqualTo(-1);
            await Assert.That(third).IsEqualTo(LowerValue);
            await Assert.That(end).IsNull();
        }
        finally
        {
            table.Release();
        }
    }

    /// <summary>Rejects invalid coded table headers and oversized ranges before a table is retained.</summary>
    /// <param name="hex">The malformed coded table payload.</param>
    /// <param name="token">Cancels table construction.</param>
    /// <returns>The invalid data assertion.</returns>
    [Test]
    [Arguments("00")]
    [Arguments("800000000000000001")]
    [Arguments("000000000000000000")]
    [Arguments("500000000000000001C2")]
    [Arguments("000000000000000001C0")]
    public async Task Rent_MalformedCodedTable_RejectsThePayload(string hex, CancellationToken token)
    {
        var encoded = Convert.FromHexString(hex);
        await Assert.That(() => CodedHuffmanTables.Rent(encoded, token).Release()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects unassigned prefixes and truncated or overflowing suffixes.</summary>
    /// <param name="hex">The malformed entropy field.</param>
    /// <param name="token">Cancels table construction.</param>
    /// <returns>The invalid data assertion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("80")]
    [Arguments("00")]
    [Arguments("0040000000")]
    public async Task ReadRequired_InvalidPrefixOrSuffix_RejectsTheField(string hex, CancellationToken token)
    {
        var encoded = Convert.FromHexString(hex);
        var table = HuffmanTable.Create([new(1, HuffmanTable.MaximumRangeBits, int.MaxValue)], token);
        await Assert.That(() => ReadField(table, encoded)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a prefix longer than one integer is decoded without overflow.</summary>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_LongCanonicalPrefix_UsesBoundedResidual(CancellationToken cancellationToken)
    {
        var table = HuffmanTable.Create([new(1, 0, 0), new(LongPrefix, 0, 1)], cancellationToken);
        var bytes = new byte[LongPrefixBytes];
        bytes[0] = 0x80;
        var reader = new MostSignificantBitReader(bytes);
        var value = table.ReadRequired(ref reader);
        var consumed = reader.BitPosition;
        await Assert.That(value).IsEqualTo(1);
        await Assert.That(consumed).IsEqualTo((long)LongPrefix);
    }

    /// <summary>Checks that three one-bit codes cannot form a canonical table.</summary>
    /// <param name="cancellationToken">Cancels table construction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_OversubscribedLengths_RejectsTable(CancellationToken cancellationToken) =>
        await Assert.That(() => HuffmanTable.Create([new(1, 0, 0), new(1, 0, 1), new(1, 0, -1)], cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Checks independently packed codewords throughout the normal ranges of table A.</summary>
    /// <param name="cancellationToken">Cancels generation.</param>
    [Test]
    public void Read_GeneratedTableACodewords_MatchTheirValues(CancellationToken cancellationToken) =>
        Gen.Int[0, LastNormalValue].Sample(
            value => CheckTableA(value, cancellationToken),
            iter: Samples,
            threads: 1);

    /// <summary>Reads a table that declares one symbol.</summary>
    /// <param name="data">The complete Huffman run data.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The count of assigned symbols.</returns>
    private static int DecodeOneSymbolLength(ReadOnlySpan<byte> data, CancellationToken token)
    {
        var reader = new MostSignificantBitReader(data);
        Span<int> counts = stackalloc int[HuffmanSymbolCodes.LengthSlots];
        Span<int> ordered = stackalloc int[1];
        return HuffmanSymbolCodes.Read(ref reader, counts, ordered, token);
    }

    /// <summary>Reads one required field from a bounded Huffman payload.</summary>
    /// <param name="table">The canonical code table for the field.</param>
    /// <param name="payload">The bytes containing the field.</param>
    /// <returns>The signed value.</returns>
    private static int ReadField(in HuffmanTable table, ReadOnlySpan<byte> payload)
    {
        var reader = new MostSignificantBitReader(payload);
        return table.ReadRequired(ref reader);
    }

    /// <summary>Writes a run table with one-bit prefixes for one or two selected codes.</summary>
    /// <param name="writer">The destination at the start of the table.</param>
    /// <param name="first">The first code to assign.</param>
    /// <param name="second">The second code to assign, or minus one.</param>
    private static void WriteRunTable(scoped ref MostSignificantBitWriter writer, int first, int second)
    {
        const int RunBits = 4;
        for (var run = 0; run <= LongRunCode; run++)
        {
            writer.Write(run == first || run == second ? 1U : 0U, RunBits);
        }
    }

    /// <summary>Builds original test bytes from one synthetic page, two glyphs and a text strip.</summary>
    /// <param name="customHeight">Whether to insert a custom table for the height delta.</param>
    /// <returns>The headerless JBIG2 segments.</returns>
    private static byte[] BuildPage(bool customHeight)
    {
        // The custom table announces only prefix 0, which encodes a height delta of 2.
        const string table = "000000023501010000000A00000000020000000380";
        const string customDictionary = "000000030021020100000010000D000000020000000267E090600080";
        return Convert.FromHexString(WhitePage + (customHeight ? table + customDictionary : StandardDictionary) + TextRegion);
    }

    /// <summary>Computes the expected pixels from the intended positions without decoding the stream.</summary>
    /// <param name="size">The expected page size.</param>
    /// <returns>The opaque white page with four black pixels.</returns>
    private static byte[] ExpectedPixels(ImageSize size)
    {
        const int FirstRowSecondMark = 4;
        const int SecondRowSecondMark = 3;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        MarkBlack(pixels, 0);
        MarkBlack(pixels, FirstRowSecondMark);
        MarkBlack(pixels, Width + 1);
        MarkBlack(pixels, Width + SecondRowSecondMark);
        return pixels;
    }

    /// <summary>Sets the red-green-blue channels of one pixel to black without changing its alpha.</summary>
    /// <param name="pixels">The expected output.</param>
    /// <param name="pixel">The zero-based pixel index.</param>
    private static void MarkBlack(Span<byte> pixels, int pixel) => pixels.Slice(pixel * PixelBytes, PixelBytes - 1).Clear();

    /// <summary>Packs a value using the published table A prefixes and checks value and consumed bits.</summary>
    /// <param name="value">A generated value from one of the three normal ranges.</param>
    /// <param name="cancellationToken">Cancels generation.</param>
    /// <returns>Whether the expected value and codeword width were read.</returns>
    private static bool CheckTableA(int value, CancellationToken cancellationToken)
    {
        const int MediumBase = 16;
        const int LargeBase = 272;
        const int WordBits = 32;
        const int ShortCodeBits = 5;
        const int MediumCodeBits = 10;
        const int LargeCodeBits = 19;
        const uint MediumPrefix = 0x200;
        const uint LargePrefix = 0x60000;
        cancellationToken.ThrowIfCancellationRequested();
        var word = value switch
        {
            < MediumBase => new Codeword((uint)value, ShortCodeBits),
            < LargeBase => new Codeword(MediumPrefix | (uint)(value - MediumBase), MediumCodeBits),
            _ => new Codeword(LargePrefix | (uint)(value - LargeBase), LargeCodeBits),
        };
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, word.Bits << (WordBits - word.Length));
        var reader = new MostSignificantBitReader(bytes);
        return StandardHuffmanTables.TableB1.ReadRequired(ref reader) == value && reader.BitPosition == word.Length;
    }

    /// <summary>One generated Huffman prefix and suffix.</summary>
    /// <param name="Bits">The codeword bits in the low-order positions.</param>
    /// <param name="Length">The number of significant codeword bits.</param>
    private readonly record struct Codeword(uint Bits, int Length);
}
