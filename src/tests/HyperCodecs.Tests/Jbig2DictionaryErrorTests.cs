// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks that malformed symbol dictionaries are rejected, whether coded with arithmetic or Huffman codes.</summary>
public sealed class Jbig2DictionaryErrorTests
{
    /// <summary>The staging buffer size of the arithmetic encoder.</summary>
    private const int StagingBytes = 512;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of states of the template zero generic coder.</summary>
    private const int GenericStates = 1 << 16;

    /// <summary>The flags of a direct arithmetic dictionary that uses template zero.</summary>
    private const ushort DirectFlags = 0x0000;

    /// <summary>The flags of an arithmetic aggregate dictionary with the compact refinement template.</summary>
    private const ushort AggregateFlags = 0x1002;

    /// <summary>The flags of an arithmetic aggregate dictionary with the full refinement template.</summary>
    private const ushort FullTemplateAggregateFlags = 0x0002;

    /// <summary>The number of symbols in the two-symbol dictionary.</summary>
    private const int TwoSymbols = 2;

    /// <summary>An export run longer than the single symbol of the dictionary.</summary>
    private const int ExcessRun = 5;

    /// <summary>The width and height of the page, in pixels.</summary>
    private const uint Side = 8;

    /// <summary>The height of the page, in pixels.</summary>
    private const uint PageRows = 2;

    /// <summary>The segment number of the arithmetic text region.</summary>
    private const uint TextNumber = 5;

    /// <summary>The segment number that the text region refers to.</summary>
    private const uint DictionaryNumber = 3;

    /// <summary>The page segment header and payload for an opaque white 8 by 2 page.</summary>
    private const string WhitePage = "000000013000010000001300000008000000020000000000000000010000";

    /// <summary>A Huffman dictionary of two diagonal glyphs whose export runs skip nothing and export two symbols.</summary>
    private const string HuffmanDictionaryPrefix = "000000030001010000001100010000000200000002B3F0009060";

    /// <summary>The text region that refers to the dictionary.</summary>
    private const string TextRegion =
        "00000004062003010000002E"
        + "0000000800000002000000000000000000"
        + "0011000000000002"
        + "010000000000000000000000000000000000"
        + "000D50";

    /// <summary>The adaptive pixel offsets that the full refinement template adds to the header.</summary>
    private static readonly byte[] FullTemplatePixels = [0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>The packed rows of the white page.</summary>
    private static readonly byte[] WhitePageRows = [byte.MaxValue, byte.MaxValue];

    /// <summary>Gets the adaptive pixel bytes of generic template zero.</summary>
    private static ReadOnlySpan<byte> Adaptive => [0x03, 0xFF, 0xFD, 0xFF, 0x02, 0xFE, 0xFE, 0xFE];

    /// <summary>Rejects each kind of malformed arithmetic dictionary.</summary>
    /// <param name="scenario">The malformed layout.</param>
    /// <param name="message">The text the error must contain.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the dictionary is rejected.</returns>
    [Test]
    [Arguments(Jbig2DictionaryScenario.EmptyClass, "empty height class")]
    [Arguments(Jbig2DictionaryScenario.EmptyAggregate, "aggregate is empty")]
    [Arguments(Jbig2DictionaryScenario.EmptyAggregateFullTemplate, "aggregate is empty")]
    [Arguments(Jbig2DictionaryScenario.ExportsShort, "different number of symbols")]
    [Arguments(Jbig2DictionaryScenario.RunBeyondSymbols, "export run")]
    [Arguments(Jbig2DictionaryScenario.RunBeyondExports, "export run")]
    [Arguments(Jbig2DictionaryScenario.NoProgress, "export run")]
    public async Task Decode_MalformedArithmeticDictionary_ThrowsInvalidData(Jbig2DictionaryScenario scenario, string message, CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(
            Convert.FromHexString(WhitePage),
            Jbig2TestStream.Segment(DictionaryNumber, SegmentPayloads.SymbolDictionary, Jbig2TestStream.FirstPage, Dictionary(scenario)),
            Convert.FromHexString(TextRegion));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining(message);
    }

    /// <summary>Releases the symbol bitmap when a text region ends its strip after the last instance.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the region is rejected.</returns>
    [Test]
    public async Task Decode_TextStripPastInstanceCount_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(
            Convert.FromHexString(WhitePage),
            Jbig2TestStream.Segment(DictionaryNumber, SegmentPayloads.SymbolDictionary, Jbig2TestStream.FirstPage, Dictionary(Jbig2DictionaryScenario.Valid)),
            Jbig2TestStream.Segment(TextNumber, SegmentPayloads.ImmediateText, Jbig2TestStream.FirstPage, TextData(endStrip: false), (byte)DictionaryNumber));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("exceeds the declared");
    }

    /// <summary>Draws a text region that uses a symbol from an arithmetic dictionary.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is compared.</returns>
    [Test]
    public async Task Decode_TextRegionWithArithmeticDictionary_DrawsTheSymbol(CancellationToken cancellationToken)
    {
        var source = Jbig2TestStream.Join(
            Convert.FromHexString(WhitePage),
            Jbig2TestStream.Segment(DictionaryNumber, SegmentPayloads.SymbolDictionary, Jbig2TestStream.FirstPage, Dictionary(Jbig2DictionaryScenario.Valid)),
            Jbig2TestStream.Segment(TextNumber, SegmentPayloads.ImmediateText, Jbig2TestStream.FirstPage, TextData(endStrip: true), (byte)DictionaryNumber));
        var destination = new byte[2];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsEquivalentTo(WhitePageRows);
    }

    /// <summary>Rejects a Huffman dictionary whose export runs cover fewer symbols than it declares.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the dictionary is rejected.</returns>
    [Test]
    public async Task Decode_HuffmanExportRunsTooShort_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        // The runs 0, 1, 1 replace the runs 0, 2: the dictionary then exports one symbol and declares two.
        var source = Convert.FromHexString($"{WhitePage}{HuffmanDictionaryPrefix}0042{TextRegion}");
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("different number of symbols");
    }

    /// <summary>Rejects Huffman dictionaries with an invalid height class, collective bitmap or export run.</summary>
    /// <param name="exports">The declared export count.</param>
    /// <param name="symbols">The declared new symbol count.</param>
    /// <param name="heads">The bits before the collective bitmap data.</param>
    /// <param name="data">The aligned collective bitmap bytes.</param>
    /// <param name="runs">The export run bits.</param>
    /// <param name="message">The text the error must contain.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the dictionary is rejected.</returns>
    [Test]
    [Arguments(2U, 2U, "10 111111", "", "", "height class is empty")]
    [Arguments(2U, 2U, "10 0", "", "", "invalid symbol width or count")]
    [Arguments(1U, 1U, "10 110 0", "", "", "invalid symbol width or count")]
    [Arguments(2U, 2U, "10 110 0 111111 00001", "00", "", "")]
    [Arguments(2U, 2U, "10 110 0 111111 00000", "9060", "00011", "export run")]
    [Arguments(1U, 2U, "10 110 0 111111 00000", "9060", "00000 00010", "export run")]
    public async Task Decode_MalformedHuffmanDictionary_ThrowsInvalidData(uint exports, uint symbols, string heads, string data, string runs, string message, CancellationToken cancellationToken)
    {
        var payload = Jbig2TestStream.Join(
            [0x00, 0x01],
            BigEndian(exports),
            BigEndian(symbols),
            Pack(heads),
            Convert.FromHexString(data),
            Pack(runs));
        var source = Jbig2TestStream.Join(
            Convert.FromHexString(WhitePage),
            Jbig2TestStream.Segment(DictionaryNumber, SegmentPayloads.SymbolDictionary, Jbig2TestStream.FirstPage, payload),
            Convert.FromHexString(TextRegion));
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining(message);
    }

    /// <summary>Writes a count in big-endian order.</summary>
    /// <param name="value">The count.</param>
    /// <returns>The four bytes.</returns>
    private static byte[] BigEndian(uint value)
    {
        var bytes = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    /// <summary>Packs bit characters, most significant bit first, padding the last byte with zeros.</summary>
    /// <param name="bits">Zeros and ones; spaces are ignored.</param>
    /// <returns>The packed bytes.</returns>
    private static byte[] Pack(string bits)
    {
        var digits = bits.Replace(" ", string.Empty, StringComparison.Ordinal);
        var bytes = new byte[(digits.Length + ByteBits - 1) / ByteBits];
        for (var index = 0; index < digits.Length; index++)
        {
            if (digits[index] == '1')
            {
                bytes[index / ByteBits] |= (byte)(0x80 >> (index % ByteBits));
            }
        }

        return bytes;
    }

    /// <summary>Builds the payload of an arithmetic symbol dictionary for a scenario.</summary>
    /// <param name="scenario">The malformed layout.</param>
    /// <returns>The dictionary payload.</returns>
    private static byte[] Dictionary(Jbig2DictionaryScenario scenario)
    {
        var payload = new FaxPayloadStorage(StagingBytes);
        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            var integers = new byte[ArithmeticIntegers.StateCount];
            var generic = new byte[GenericStates];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Height, 1);
            WriteScenario(scenario, ref encoder, integers, generic);
            encoder.Finish();
            return Header(scenario, payload.WrittenSpan);
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Writes the height class and export runs of a scenario.</summary>
    /// <param name="scenario">The malformed layout.</param>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="integers">The integer states.</param>
    /// <param name="generic">The bitmap states.</param>
    private static void WriteScenario(Jbig2DictionaryScenario scenario, scoped ref ArithmeticEncoder encoder, byte[] integers, byte[] generic)
    {
        switch (scenario)
        {
            case Jbig2DictionaryScenario.EmptyClass:
            {
                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, null);
                break;
            }

            case Jbig2DictionaryScenario.EmptyAggregate or Jbig2DictionaryScenario.EmptyAggregateFullTemplate:
            {
                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, 1);
                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Aggregate, 0);
                break;
            }

            case Jbig2DictionaryScenario.RunBeyondExports:
            {
                WriteTwoSymbols(ref encoder, integers, generic);
                break;
            }

            default:
            {
                WriteOneSymbol(ref encoder, integers, generic);
                var (first, second) = scenario switch
                {
                    Jbig2DictionaryScenario.Valid => (0, 1),
                    Jbig2DictionaryScenario.ExportsShort => (1, -1),
                    Jbig2DictionaryScenario.RunBeyondSymbols => (ExcessRun, -1),
                    _ => (0, 0),
                };
                ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Export, first);
                if (second >= 0)
                {
                    ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Export, second);
                }

                break;
            }
        }
    }

    /// <summary>Builds the payload of an arithmetic text region that places the dictionary's only symbol once.</summary>
    /// <param name="endStrip">Whether the strip ends after the instance instead of continuing.</param>
    /// <returns>The region payload.</returns>
    private static byte[] TextData(bool endStrip)
    {
        var payload = new FaxPayloadStorage(StagingBytes);
        try
        {
            Span<byte> staging = stackalloc byte[StagingBytes];
            var integers = new byte[ArithmeticIntegers.StateCount];
            var encoder = new ArithmeticEncoder(ref payload, staging);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Strip, 0);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Strip, 0);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.First, 0);
            ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Next, endStrip ? null : 0);
            encoder.Finish();
            var instances = new byte[sizeof(ushort) + sizeof(uint)];
            BinaryPrimitives.WriteUInt32BigEndian(instances.AsSpan(sizeof(ushort)), 1);
            return [.. Jbig2TestStream.Region(Side, PageRows, 0, 0, 0), .. instances, .. payload.WrittenSpan];
        }
        finally
        {
            payload.Release();
        }
    }

    /// <summary>Writes two white one-pixel symbols and export runs that skip none and export both.</summary>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="integers">The integer states.</param>
    /// <param name="generic">The bitmap states.</param>
    private static void WriteTwoSymbols(scoped ref ArithmeticEncoder encoder, byte[] integers, byte[] generic)
    {
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, 1);
        encoder.WriteBit(ref generic[0], 0);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, 0);
        encoder.WriteBit(ref generic[0], 0);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, null);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Export, 0);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Export, TwoSymbols);
    }

    /// <summary>Writes one white one-pixel symbol and the end of its height class.</summary>
    /// <param name="encoder">The arithmetic stream.</param>
    /// <param name="integers">The integer states.</param>
    /// <param name="generic">The bitmap states.</param>
    private static void WriteOneSymbol(scoped ref ArithmeticEncoder encoder, byte[] integers, byte[] generic)
    {
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, 1);
        encoder.WriteBit(ref generic[0], 0);
        ArithmeticIntegers.Write(ref encoder, integers, IntegerContext.Width, null);
    }

    /// <summary>Prefixes the arithmetic data with the dictionary header.</summary>
    /// <param name="scenario">The malformed layout.</param>
    /// <param name="data">The arithmetic data.</param>
    /// <returns>The dictionary payload.</returns>
    private static byte[] Header(Jbig2DictionaryScenario scenario, ReadOnlySpan<byte> data)
    {
        var created = scenario == Jbig2DictionaryScenario.RunBeyondExports ? (uint)TwoSymbols : 1U;
        var counts = new byte[sizeof(uint) + sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(counts, 1);
        BinaryPrimitives.WriteUInt32BigEndian(counts.AsSpan(sizeof(uint)), created);
        var flags = new byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16BigEndian(flags, scenario switch
        {
            Jbig2DictionaryScenario.EmptyAggregate => AggregateFlags,
            Jbig2DictionaryScenario.EmptyAggregateFullTemplate => FullTemplateAggregateFlags,
            _ => DirectFlags,
        });
        var refinementPixels = scenario == Jbig2DictionaryScenario.EmptyAggregateFullTemplate ? FullTemplatePixels : [];
        return [.. flags, .. Adaptive, .. refinementPixels, .. counts, .. data];
    }

    /// <summary>Decodes a stream into a packed page.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken cancellationToken) =>
        Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, new byte[2], cancellationToken);
}
