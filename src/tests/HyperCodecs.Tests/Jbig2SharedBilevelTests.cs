// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks exact shared glyphs and the PDF streams which reference them.</summary>
public sealed class Jbig2SharedBilevelTests
{
    /// <summary>The number of distinct glyphs on the many-glyph page, which is more than the stack buffers hold.</summary>
    private const int ManyGlyphCount = 265;

    /// <summary>Checks that translated glyphs, including a diagonal join, share one dictionary.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The export count and exact sample assertions.</returns>
    [Test]
    public async Task EncodeSharedEmbeddedBilevel_TranslatedGlyphs_ReusesGlobalSymbols(CancellationToken token)
    {
        const int FirstWidth = 19;
        const int FirstHeight = 9;
        const int SecondWidth = 27;
        const int SecondHeight = 13;
        const int BlankWidth = 11;
        const int BlankHeight = 7;
        const int RightOfFirstPage = 11;
        const int RightOfSecondPage = 17;
        const int LowerStrip = 7;
        var first = new ImageSize(FirstWidth, FirstHeight);
        var second = new ImageSize(SecondWidth, SecondHeight);
        var blank = new ImageSize(BlankWidth, BlankHeight);
        var firstBitmap = NewWhite(first);
        var secondBitmap = NewWhite(second);
        var blankBitmap = NewWhite(blank);
        Draw(firstBitmap, first, new(1, 1));
        Draw(firstBitmap, first, new(RightOfFirstPage, 1));
        Draw(secondBitmap, second, new(RightOfSecondPage, 0));
        Draw(secondBitmap, second, new(0, LowerStrip));
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> pageA = new();
        ArrayBufferWriter<byte> pageB = new();
        ArrayBufferWriter<byte> pageC = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel([new(firstBitmap, first, pageA), new(secondBitmap, second, pageB), new(blankBitmap, blank, pageC)], globals, token);

        const int TwoGlyphs = 2;
        const int ExportCountOffset = Jbig2Encoder.SegmentHeaderLength + sizeof(ushort);
        var reader = new Jbig2SegmentReader(globals.WrittenSpan, embedded: true, token);
        var single = reader.TryRead(out var dictionary, token) && !reader.TryRead(out _, token);
        await Assert.That(single).IsTrue();
        await Assert.That(dictionary.Type).IsEqualTo(SegmentPayloads.SymbolDictionary);
        await Assert.That(dictionary.Page).IsEqualTo(0U);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(globals.WrittenSpan[ExportCountOffset..])).IsEqualTo((uint)TwoGlyphs);
        await Assert.That(UsesDictionary(pageA.WrittenSpan, dictionary.Number, token)).IsTrue();
        await Assert.That(UsesDictionary(pageB.WrittenSpan, dictionary.Number, token)).IsTrue();
        await Assert.That(pageC.WrittenCount).IsEqualTo(Jbig2Encoder.SegmentHeaderLength + Jbig2Encoder.PageInformationLength);
        await Assert.That(Matches(pageA, globals, firstBitmap, first, token) && Matches(pageB, globals, secondBitmap, second, token) && Matches(pageC, globals, blankBitmap, blank, token)).IsTrue();
    }

    /// <summary>Checks white pages and invalid later input before any output is written.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The empty and validation assertions.</returns>
    [Test]
    public async Task EncodeSharedEmbeddedBilevel_EmptyBlankOrInvalid_WritesOnlyValidPageInformation(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var pixels = new byte[] { 0x80 };
        ArrayBufferWriter<byte> page = new();
        ArrayBufferWriter<byte> globals = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel([], globals, token);
        await Assert.That(globals.WrittenCount).IsEqualTo(0);

        await Assert.That(() => Jbig2Images.EncodeSharedEmbeddedBilevel([new(pixels, size, page), new(default, size, new ArrayBufferWriter<byte>())], globals, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jbig2Images.EncodeSharedEmbeddedBilevel([new(pixels, size, globals)], globals, token)).Throws<ArgumentException>();
        await Assert.That(page.WrittenCount).IsEqualTo(0);
        await Assert.That(globals.WrittenCount).IsEqualTo(0);

        Jbig2Images.EncodeSharedEmbeddedBilevel([new(pixels, size, page)], globals, token);
        await Assert.That(globals.WrittenCount).IsEqualTo(0);
        await Assert.That(Matches(page, globals, pixels, size, token)).IsTrue();
    }

    /// <summary>Checks packed random rows with unrelated and repeated pixels across a batch.</summary>
    /// <param name="token">Cancels generated cases.</param>
    [Test]
    public void EncodeSharedEmbeddedBilevel_GeneratedRows_PreservesEveryVisibleSample(CancellationToken token)
    {
        const int MaximumWidth = 401;
        const int MaximumHeight = 23;
        const int Cases = 160;
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], Gen.Int, static (width, height, seed) => new Sample(new(width, height), seed))
            .Sample(sample => RoundTrip(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks glyphs whose trimming reverses the order of their seed columns.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The visible sample assertion.</returns>
    [Test]
    public async Task EncodeSharedEmbeddedBilevel_TrimmedColumnsOutOfOrder_PreservesBothGlyphs(CancellationToken token)
    {
        const int Dimension = 27;
        const int Dot = 10;
        const int DiagonalStart = 23;
        const int Top = 2;
        var size = new ImageSize(Dimension, Dimension);
        var pixels = NewWhite(size);
        var stride = BilevelBitmap.GetStride(size.Width);
        BilevelBitmap.Write(pixels.AsSpan(Top * stride, stride), Dot, false);
        for (var row = 0; row <= DiagonalStart; row++)
        {
            BilevelBitmap.Write(pixels.AsSpan((Top + row) * stride, stride), DiagonalStart - row, false);
        }

        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> page = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel([new(pixels, size, page)], globals, token);
        await Assert.That(Matches(page, globals, pixels, size, token)).IsTrue();
    }

    /// <summary>Checks that a page larger than the text-region raster limit still round-trips as packed doubly modified read.</summary>
    /// <param name="chooseSmallest">Whether to provide an additional eligible page and compare sizes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The fallback segment and packed samples assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodeSharedEmbeddedBilevel_LargePackedPage_UsesLosslessModifiedModifiedReadWithoutGlobals(bool chooseSmallest, CancellationToken token)
    {
        const int Width = 16_384;
        const int Height = 32_768;
        const byte BlackFirst = 0x7F;
        const byte BlackLast = 0xFE;
        var size = new ImageSize(Width, Height);
        var pixels = NewWhite(size);
        pixels[0] = BlackFirst;
        pixels[^1] = BlackLast;
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> page = new();
        if (chooseSmallest)
        {
            byte[] white = [byte.MaxValue];
            var blank = new Jbig2BilevelPage(white, new(1, 1), new ArrayBufferWriter<byte>());
            _ = Jbig2Images.EncodeSmallestEmbeddedBilevel([blank, new(pixels, size, page)], globals, token);
        }
        else
        {
            Jbig2Images.EncodeSharedEmbeddedBilevel([new(pixels, size, page)], globals, token);
        }

        var reader = new Jbig2SegmentReader(page.WrittenSpan, embedded: true, token);
        var generic = reader.TryRead(out _, token) && reader.TryRead(out var region, token) && region.Type == SegmentPayloads.LosslessGeneric;
        pixels.AsSpan().Clear();
        Jbig2Images.DecodeEmbeddedBilevel(page.WrittenSpan, globals.WrittenSpan, size, pixels, token);

        await Assert.That(globals.WrittenCount).IsEqualTo(0);
        await Assert.That(generic).IsTrue();
        await Assert.That(pixels[0]).IsEqualTo(BlackFirst);
        await Assert.That(pixels[^1]).IsEqualTo(BlackLast);
        await Assert.That(pixels.AsSpan(1, pixels.Length - sizeof(ushort)).ContainsAnyExcept(byte.MaxValue)).IsFalse();
    }

    /// <summary>Checks that choosing the smallest output for pages that all exceed the text-region raster limit writes each page independently.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The empty globals and the packed samples assertions.</returns>
    [Test]
    public async Task EncodeSmallestEmbeddedBilevel_OnlyLargePages_WritesIndependentPages(CancellationToken token)
    {
        const int Width = 16_384;
        const int Height = 32_768;
        const byte BlackFirst = 0x7F;
        var size = new ImageSize(Width, Height);
        var pixels = NewWhite(size);
        pixels[0] = BlackFirst;
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> page = new();
        var shared = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, page)], globals, token);
        pixels.AsSpan().Clear();
        Jbig2Images.DecodeEmbeddedBilevel(page.WrittenSpan, globals.WrittenSpan, size, pixels, token);

        await Assert.That(shared).IsFalse();
        await Assert.That(globals.WrittenCount).IsEqualTo(0);
        await Assert.That(pixels[0]).IsEqualTo(BlackFirst);
    }

    /// <summary>Checks that a large textured page, where arithmetic coding beats doubly modified read, is written independently.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The empty globals and the packed samples assertions.</returns>
    [Test]
    public async Task EncodeSmallestEmbeddedBilevel_LargeTexturedPage_WritesArithmeticPage(CancellationToken token)
    {
        const int Width = 16_384;
        const int Height = 32_768;
        const byte Even = 0xAA;
        const byte Odd = 0x55;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        var stride = BilevelBitmap.GetStride(Width);
        for (var row = 0; row < Height; row++)
        {
            pixels.AsSpan(row * stride, stride).Fill((row & 1) == 0 ? Even : Odd);
        }

        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> page = new();
        var shared = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, page)], globals, token);
        var reader = new Jbig2SegmentReader(page.WrittenSpan, embedded: true, token);
        _ = reader.TryRead(out _, token);
        _ = reader.TryRead(out var region, token);
        var flags = page.WrittenSpan[region.DataOffset + SegmentPayloads.GenericFlagsOffset];

        await Assert.That(shared).IsFalse();
        await Assert.That(region.Type).IsEqualTo(SegmentPayloads.LosslessGeneric);
        await Assert.That(flags & SegmentPayloads.ModifiedModifiedReadFlag).IsEqualTo(0);
    }

    /// <summary>Exercises rented ID and page range storage with distinct symbols crossing staging boundaries.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact pixel and exported identifier count assertions.</returns>
    [Test]
    public async Task EncodeSharedEmbeddedBilevel_LargeDictionaryAndBatch_PreservesEveryIdentifier(CancellationToken token)
    {
        const int Pages = 35;
        var (size, pixels) = ManyGlyphs(token);
        var batch = new Jbig2BilevelPage[Pages];
        var writers = new ArrayBufferWriter<byte>[Pages];
        for (var index = 0; index < batch.Length; index++)
        {
            writers[index] = new();
            batch[index] = new(pixels, size, writers[index]);
        }

        ArrayBufferWriter<byte> globals = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel(batch, globals, token);
        const int ExportCountOffset = Jbig2Encoder.SegmentHeaderLength + sizeof(ushort);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(globals.WrittenSpan[ExportCountOffset..])).IsEqualTo((uint)ManyGlyphCount);
        await Assert.That(Array.TrueForAll(writers, page => Matches(page, globals, pixels, size, token))).IsTrue();
    }

    /// <summary>Checks that an approximate batch with more distinct glyphs than the stack buffers hold still decodes within the budget.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after the page is decoded.</returns>
    [Test]
    public async Task EncodeApproximateEmbeddedBilevel_ManyDistinctGlyphs_UsesRentedBuffers(CancellationToken token)
    {
        const int Pages = 35;
        var (size, pixels) = ManyGlyphs(token);
        ArrayBufferWriter<byte> globals = new();
        var writers = new ArrayBufferWriter<byte>[Pages];
        var batch = new Jbig2BilevelPage[Pages];
        for (var index = 0; index < batch.Length; index++)
        {
            writers[index] = new();
            batch[index] = new(pixels, size, writers[index]);
        }

        var result = SharedBilevelEncoding.Encode(batch, globals, selectSmallest: false, 1, SharedBilevelRefinement.None, token);
        await Assert.That(result).IsNotEqualTo(Jbig2BilevelEncoding.Independent);
        var decoded = new byte[pixels.Length];
        Jbig2Images.DecodeEmbeddedBilevel(writers[0].WrittenSpan, globals.WrittenSpan, size, decoded, token);
        await Assert.That(decoded.Length).IsEqualTo(pixels.Length);
    }

    /// <summary>Draws one narrow glyph for each of many distinct column patterns.</summary>
    /// <param name="token">Cancels drawing.</param>
    /// <returns>The page size and its white-one samples.</returns>
    private static (ImageSize Size, byte[] Pixels) ManyGlyphs(CancellationToken token)
    {
        const int Cell = 13;
        const int Height = 9;
        var size = new ImageSize(ManyGlyphCount * Cell, Height);
        var pixels = NewWhite(size);
        var stride = BilevelBitmap.GetStride(size.Width);
        for (var glyph = 0; glyph < ManyGlyphCount; glyph++)
        {
            token.ThrowIfCancellationRequested();
            for (var row = 0; row < Height; row++)
            {
                var line = pixels.AsSpan(row * stride, stride);
                BilevelBitmap.Write(line, glyph * Cell, false);
                BilevelBitmap.Write(line, (glyph * Cell) + 1, (glyph & (1 << row)) == 0);
            }
        }

        return (size, pixels);
    }

    /// <summary>Checks the exact samples of two generated images encoded with the same dictionary.</summary>
    /// <param name="sample">The size and reproducible seed.</param>
    /// <param name="token">Cancels the case.</param>
    /// <returns>Whether every visible bit survived unchanged.</returns>
    private static bool RoundTrip(Sample sample, CancellationToken token)
    {
        var (size, seed) = sample;
        var random = new SeededRandom(seed);
        var first = NewWhite(size);
        var second = NewWhite(size);
        random.NextBytes(first);
        random.NextBytes(second);
        ArrayBufferWriter<byte> pageA = new();
        ArrayBufferWriter<byte> pageB = new();
        ArrayBufferWriter<byte> globals = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel([new(first, size, pageA), new(second, size, pageB)], globals, token);
        return Matches(pageA, globals, first, size, token) && Matches(pageB, globals, second, size, token);
    }

    /// <summary>Fills one PDF bitmap with white, including its padding.</summary>
    /// <param name="size">The visible dimensions.</param>
    /// <returns>A byte-aligned white raster.</returns>
    private static byte[] NewWhite(ImageSize size)
    {
        var result = new byte[BilevelBitmap.GetLength(size)];
        result.AsSpan().Fill(byte.MaxValue);
        return result;
    }

    /// <summary>Paints two distinct glyphs that can be matched after translation.</summary>
    /// <param name="pixels">The page raster.</param>
    /// <param name="size">The page dimensions.</param>
    /// <param name="point">The origin of the glyph pair.</param>
    private static void Draw(Span<byte> pixels, ImageSize size, TextPoint point)
    {
        const int DiagonalRun = 5;
        const int DotOffset = 6;
        var stride = BilevelBitmap.GetStride(size.Width);
        for (var index = 0; index < DiagonalRun; index++)
        {
            BilevelBitmap.Write(pixels.Slice((point.Across + index) * stride, stride), point.Along + index, false);
        }

        BilevelBitmap.Write(pixels.Slice(point.Across * stride, stride), point.Along + DotOffset, false);
    }

    /// <summary>Checks the local text region's dictionary reference.</summary>
    /// <param name="page">The embedded page stream.</param>
    /// <param name="dictionary">The global segment number.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>Whether the page contains exactly the expected reference.</returns>
    private static bool UsesDictionary(ReadOnlySpan<byte> page, uint dictionary, CancellationToken token)
    {
        var reader = new Jbig2SegmentReader(page, embedded: true, token);
        return reader.TryRead(out var information, token) && information.Type == SegmentPayloads.PageInformation
            && reader.TryRead(out var text, token) && text.Type == SegmentPayloads.LosslessText
            && text.ReferenceCount == 1 && page[text.ReferenceOffset] == dictionary && !reader.TryRead(out _, token);
    }

    /// <summary>Compares the decoded page to the original after masking unused bits.</summary>
    /// <param name="page">The local segments.</param>
    /// <param name="globals">The shared dictionary bytes.</param>
    /// <param name="expected">The original packed samples.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether all output bits match, including cleared padding.</returns>
    private static bool Matches(ArrayBufferWriter<byte> page, ArrayBufferWriter<byte> globals, byte[] expected, ImageSize size, CancellationToken token)
    {
        var actual = new byte[expected.Length];
        Jbig2Images.DecodeEmbeddedBilevel(page.WrittenSpan, globals.WrittenSpan, size, actual, token);
        var stride = BilevelBitmap.GetStride(size.Width);
        const int Bits = PackedRegionRows.BytePixels;
        var mask = (byte)(byte.MaxValue << (-size.Width & (Bits - 1)));
        for (var offset = stride - 1; offset < expected.Length; offset += stride)
        {
            expected[offset] &= mask;
        }

        return expected.AsSpan().SequenceEqual(actual);
    }

    /// <summary>A generated pair of input rasters.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Seed">The seed of the generator.</param>
    private readonly record struct Sample(ImageSize Size, int Seed);
}
