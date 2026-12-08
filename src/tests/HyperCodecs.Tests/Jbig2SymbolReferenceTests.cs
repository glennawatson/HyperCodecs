// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks how dictionaries and coded Huffman tables are registered, referenced and released.</summary>
public sealed class Jbig2SymbolReferenceTests
{
    /// <summary>The width of the test page.</summary>
    private const uint Width = 8;

    /// <summary>The height of the test page.</summary>
    private const uint Height = 2;

    /// <summary>The segment type of a coded Huffman table.</summary>
    private const byte CodedTable = 53;

    /// <summary>The first table segment number.</summary>
    private const byte FirstTable = 1;

    /// <summary>The number of tables a segment may refer to.</summary>
    private const int TableLimit = 8;

    /// <summary>The segment number of the dictionary that refers to the tables.</summary>
    private const uint DictionaryNumber = 20;

    /// <summary>The shift of the reference count in the short header form.</summary>
    private const int CountShift = 5;

    /// <summary>The number of references that fit the short header form.</summary>
    private const int LongCountBytes = 4;

    /// <summary>The bits that mark the long header form.</summary>
    private const uint LongForm = 0xE0000000;

    /// <summary>The number of reference bits per retention byte.</summary>
    private const int RetentionBits = 8;

    /// <summary>A coded Huffman table with one range line.</summary>
    private static readonly byte[] TablePayload = [0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x03, 0x80];

    /// <summary>A text region payload with no flags and no instances.</summary>
    private static readonly byte[] TextPayload = [.. Jbig2TestStream.Region(Width, Height, 0, 0, 0), 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0xAC];

    /// <summary>The payload of an empty Huffman symbol dictionary whose bitmap sizes use a coded table.</summary>
    private static readonly byte[] CustomSizeDictionary = [0x00, 0x41, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    /// <summary>The payload of an empty Huffman symbol dictionary.</summary>
    private static readonly byte[] EmptyHuffmanDictionary = [0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    /// <summary>Rejects two dictionaries that share a segment number.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_DuplicateDictionaryNumber_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var dictionary = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.SymbolDictionary, Jbig2TestStream.FirstPage, EmptyHuffmanDictionary);
        var source = Jbig2TestStream.Join(Page(), dictionary, dictionary);
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("duplicate dictionary");
    }

    /// <summary>Rejects a dictionary that refers to more custom tables than a segment may use.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_TooManyCodedTables_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var tables = Enumerable.Range(FirstTable, TableLimit + 1).Select(static number => (byte)number).ToArray();
        var source = Jbig2TestStream.Join(Page(), Tables(tables), Dictionary(tables), Text());
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("too many coded Huffman tables");
    }

    /// <summary>Rejects a dictionary that refers to a table that none of its fields select, and reuses a decoded table.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_UnusedCodedTable_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[] tables = [FirstTable, FirstTable];
        var source = Jbig2TestStream.Join(Page(), Tables([FirstTable]), Dictionary(tables), Text());
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("unused Huffman tables");
    }

    /// <summary>Uses a coded table for the bitmap sizes of a Huffman dictionary.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task Decode_CodedTableForBitmapSizes_Decodes(CancellationToken cancellationToken)
    {
        byte[] tables = [FirstTable];
        var source = Jbig2TestStream.Join(Page(), Tables(tables), Dictionary(tables, CustomSizeDictionary), Text());
        var destination = new byte[(int)Height];
        _ = Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, destination, cancellationToken);
        await Assert.That(destination).IsNotEmpty();
    }

    /// <summary>Rejects a shared dictionary that refers to a dictionary of one page.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_SharedDictionaryReferringToPageDictionary_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var pageDictionary = Jbig2TestStream.Segment(FirstTable, SegmentPayloads.SymbolDictionary, Jbig2TestStream.FirstPage, EmptyHuffmanDictionary);
        var shared = Jbig2TestStream.Segment(Jbig2TestStream.ThirdSegment, SegmentPayloads.SymbolDictionary, 0, EmptyHuffmanDictionary, FirstTable);
        var text = Jbig2TestStream.Segment(Jbig2TestStream.FourthSegment, SegmentPayloads.ImmediateText, Jbig2TestStream.FirstPage, TextPayload, (byte)Jbig2TestStream.ThirdSegment);
        var source = Jbig2TestStream.Join(Page(), pageDictionary, shared, text);
        await Assert.That(() => Decode(source, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("available segment");
    }

    /// <summary>Builds the page information segment, whose number is zero.</summary>
    /// <returns>The segment bytes.</returns>
    private static byte[] Page() => Jbig2TestStream.Segment(
        Jbig2TestStream.FirstSegment,
        SegmentPayloads.PageInformation,
        Jbig2TestStream.FirstPage,
        Jbig2TestStream.PageInformation(Width, Height, 0, 0));

    /// <summary>Builds one coded table segment for each number.</summary>
    /// <param name="numbers">The segment numbers.</param>
    /// <returns>The segments.</returns>
    private static byte[] Tables(byte[] numbers) =>
        [.. numbers.SelectMany(static number => Jbig2TestStream.Segment(number, CodedTable, Jbig2TestStream.FirstPage, TablePayload))];

    /// <summary>Builds a Huffman dictionary that refers to the tables, with a header that has a long reference count when needed.</summary>
    /// <param name="tables">The referred-to table numbers.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Dictionary(byte[] tables) => Dictionary(tables, EmptyHuffmanDictionary);

    /// <summary>Builds a Huffman dictionary with the given payload that refers to the tables.</summary>
    /// <param name="tables">The referred-to table numbers.</param>
    /// <param name="payload">The dictionary payload.</param>
    /// <returns>The segment bytes.</returns>
    private static byte[] Dictionary(byte[] tables, byte[] payload)
    {
        var header = new byte[sizeof(uint) + 1];
        BinaryPrimitives.WriteUInt32BigEndian(header, DictionaryNumber);
        header[sizeof(uint)] = SegmentPayloads.SymbolDictionary;
        var reference = tables.Length <= LongCountBytes
            ? new[] { (byte)(tables.Length << CountShift) }
            : LongReferenceCount(tables.Length);
        var length = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
        return [.. header, .. reference, .. tables, (byte)Jbig2TestStream.FirstPage, .. length, .. payload];
    }

    /// <summary>Builds the text region that refers to the dictionary after the tables.</summary>
    /// <returns>The segment bytes.</returns>
    private static byte[] Text() => Jbig2TestStream.Segment(
        DictionaryNumber + 1,
        SegmentPayloads.ImmediateText,
        Jbig2TestStream.FirstPage,
        TextPayload,
        (byte)DictionaryNumber);

    /// <summary>Builds the reference count field in its long form.</summary>
    /// <param name="count">The number of references.</param>
    /// <returns>The count and retention bytes.</returns>
    private static byte[] LongReferenceCount(int count)
    {
        var field = new byte[sizeof(uint) + (count / RetentionBits) + 1];
        BinaryPrimitives.WriteUInt32BigEndian(field, LongForm | (uint)count);
        return field;
    }

    /// <summary>Decodes a stream into a packed page.</summary>
    /// <param name="source">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(byte[] source, CancellationToken cancellationToken) =>
        Jbig2Images.DecodeEmbeddedBilevel(source, [], Jbig2TestStream.FirstPage, new byte[(int)Height], cancellationToken);
}
