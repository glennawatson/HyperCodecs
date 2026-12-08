// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Verifies exact PDF segments and the cost of choosing a shared dictionary.</summary>
public sealed class Jbig2SizeSelectionTests
{
    /// <summary>The full byte cost of a page that has no visible ink.</summary>
    private const int BlankLength = Jbig2Encoder.SegmentHeaderLength + Jbig2Encoder.PageInformationLength;

    /// <summary>Checks that keeping one dictionary does not force every page to use it.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The encoding choice and pixel equality assertions.</returns>
    [Test]
    public async Task EncodeSmallestEmbeddedBilevel_MixedBatch_UsesTextAndIndependentModifiedModifiedRead(CancellationToken token)
    {
        const int TextWidth = 321;
        const int TextHeight = 171;
        const int SolidSide = 19;
        var textSize = new ImageSize(TextWidth, TextHeight);
        var solidSize = new ImageSize(SolidSide, SolidSide);
        var text = Jbig2SizeSelectionInput.RepeatedTexturedMark(textSize);
        var solid = new byte[BilevelBitmap.GetLength(solidSize)];
        var solidStride = BilevelBitmap.GetStride(solidSize.Width);
        const byte WhitePadding = 0x1F;
        for (var rowEnd = solidStride - 1; rowEnd < solid.Length; rowEnd += solidStride)
        {
            solid[rowEnd] = WhitePadding;
        }

        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> textPage = new();
        ArrayBufferWriter<byte> solidPage = new();
        var shares = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(text, textSize, textPage), new(solid, solidSize, solidPage)], globals, token);

        await Assert.That(shares && globals.WrittenCount > 0).IsTrue();
        await Assert.That(RegionType(textPage, token)).IsEqualTo(SegmentPayloads.LosslessText);
        await Assert.That(RegionType(solidPage, token)).IsEqualTo(SegmentPayloads.LosslessGeneric);
        await Assert.That(DecodedEquals(textPage, globals, text, textSize, token)).IsTrue();
        await Assert.That(DecodedEquals(solidPage, globals, solid, solidSize, token)).IsTrue();
    }

    /// <summary>Checks that a candidate which saves local bytes is discarded if the dictionary costs more.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The size and segment selection assertions.</returns>
    [Test]
    public async Task EncodeSmallestEmbeddedBilevel_DictionaryDoesNotPay_WritesNoGlobals(CancellationToken token)
    {
        const int Width = 15;
        const int Height = 11;
        var size = new ImageSize(Width, Height);
        var pixels = Jbig2SizeSelectionInput.RepeatedMarks(size, 1);
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> selected = new();
        ArrayBufferWriter<byte> shared = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel([new(pixels, size, shared)], globals, token);
        var independent = IndependentLength(pixels, size, shared, token);
        var sharedCost = shared.WrittenCount + globals.WrittenCount;
        globals.ResetWrittenCount();
        var shares = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, selected)], globals, token);

        await Assert.That(sharedCost >= independent).IsTrue();
        await Assert.That(shares).IsFalse();
        await Assert.That(globals.WrittenCount).IsEqualTo(0);
        await Assert.That(selected.WrittenCount).IsEqualTo(independent);
        await Assert.That(DecodedEquals(selected, globals, pixels, size, token)).IsTrue();
    }

    /// <summary>Checks empty and white pages, including clear padding bits.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The no-globals and local metadata assertions.</returns>
    [Test]
    public async Task EncodeSmallestEmbeddedBilevel_EmptyOrWhiteBatch_NeedsNoBitmap(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        byte[] pixels = [0x80];
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> page = new();
        var empty = Jbig2Images.EncodeSmallestEmbeddedBilevel([], globals, token);
        var white = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, page)], globals, token);
        await Assert.That(empty || white).IsFalse();
        await Assert.That(globals.WrittenCount).IsEqualTo(0);
        await Assert.That(page.WrittenCount).IsEqualTo(BlankLength);
        await Assert.That(DecodedEquals(page, globals, pixels, size, token)).IsTrue();
    }

    /// <summary>Checks that a textured page selects arithmetic coding when doubly modified read and shared coding cost more.</summary>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The chosen bytes and decoded pixels.</returns>
    [Test]
    public async Task EncodeSmallestEmbeddedBilevel_TexturedPage_SelectsArithmetic(CancellationToken token)
    {
        const int Width = 129;
        const int Height = 95;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[BilevelBitmap.GetLength(size)];
        new SeededRandom(Width).NextBytes(pixels);
        ArrayBufferWriter<byte> arithmetic = new();
        ArrayBufferWriter<byte> modifiedModifiedRead = new();
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> result = new();
        Jbig2Images.EncodeArithmeticEmbeddedBilevel(pixels, size, arithmetic, token);
        Jbig2Images.EncodeEmbeddedBilevel(pixels, size, modifiedModifiedRead, token);
        var shares = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, result)], globals, token);

        await Assert.That(arithmetic.WrittenCount).IsLessThan(modifiedModifiedRead.WrittenCount);
        await Assert.That(shares).IsFalse();
        await Assert.That(result.WrittenCount).IsEqualTo(arithmetic.WrittenCount);
        await Assert.That(RegionType(result, token)).IsEqualTo(SegmentPayloads.LosslessGeneric);
        await Assert.That(DecodedEquals(result, globals, pixels, size, token)).IsTrue();
    }

    /// <summary>Checks the encoder's selected byte count against the independent and shared streams.</summary>
    /// <param name="token">Cancels generated cases.</param>
    [Test]
    public void EncodeSmallestEmbeddedBilevel_GeneratedBatches_MatchesExactCandidateCosts(CancellationToken token)
    {
        const int MaximumWidth = 109;
        const int MaximumHeight = 71;
        const int Cases = 140;
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], Gen.Int, static (width, height, seed) => new Sample(new(width, height), seed))
            .Sample(sample => VerifyCosts(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Applies the selection formula to separately encoded raw candidates.</summary>
    /// <param name="sample">The input size and entropy seed.</param>
    /// <param name="token">Cancels the sample.</param>
    /// <returns>Whether sizes and decoded symbols match.</returns>
    private static bool VerifyCosts(Sample sample, CancellationToken token)
    {
        var (size, seed) = sample;
        var text = Jbig2SizeSelectionInput.RepeatedMarks(size, 0);
        var noise = new byte[BilevelBitmap.GetLength(size)];
        new SeededRandom(seed).NextBytes(noise);
        ArrayBufferWriter<byte> sharedGlobals = new();
        ArrayBufferWriter<byte> sharedText = new();
        ArrayBufferWriter<byte> sharedNoise = new();
        Jbig2Images.EncodeSharedEmbeddedBilevel([new(text, size, sharedText), new(noise, size, sharedNoise)], sharedGlobals, token);

        var independentText = IndependentLength(text, size, sharedText, token);
        var independentNoise = IndependentLength(noise, size, sharedNoise, token);
        var single = independentText + independentNoise;
        var mixed = Math.Min(independentText, sharedText.WrittenCount) + Math.Min(independentNoise, sharedNoise.WrittenCount) + sharedGlobals.WrittenCount;

        ArrayBufferWriter<byte> chosenGlobals = new();
        ArrayBufferWriter<byte> chosenText = new();
        ArrayBufferWriter<byte> chosenNoise = new();
        var usesGlobals = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(text, size, chosenText), new(noise, size, chosenNoise)], chosenGlobals, token);
        var length = chosenGlobals.WrittenCount + chosenText.WrittenCount + chosenNoise.WrittenCount;
        return length == Math.Min(single, mixed) && usesGlobals == (mixed < single)
            && DecodedEquals(chosenText, chosenGlobals, text, size, token) && DecodedEquals(chosenNoise, chosenGlobals, noise, size, token);
    }

    /// <summary>Gets the independent candidate length, or the fixed metadata cost of a white page.</summary>
    /// <param name="pixels">The original packed samples.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="shared">The earlier shared candidate used to identify white pages.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The independent segment length.</returns>
    private static int IndependentLength(ReadOnlySpan<byte> pixels, ImageSize size, ArrayBufferWriter<byte> shared, CancellationToken token)
    {
        if (shared.WrittenCount == BlankLength)
        {
            return BlankLength;
        }

        ArrayBufferWriter<byte> writer = new();
        Jbig2Images.EncodeEmbeddedBilevel(pixels, size, writer, token);
        var modifiedModifiedRead = writer.WrittenCount;
        writer.ResetWrittenCount();
        Jbig2Images.EncodeArithmeticEmbeddedBilevel(pixels, size, writer, token);
        return Math.Min(modifiedModifiedRead, writer.WrittenCount);
    }

    /// <summary>Decodes a selected page with the batch's globals and compares only visible pixels.</summary>
    /// <param name="page">The local segments.</param>
    /// <param name="globals">The optional shared segments.</param>
    /// <param name="expected">The original packed rows.</param>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the decoded page is exact.</returns>
    private static bool DecodedEquals(ArrayBufferWriter<byte> page, ArrayBufferWriter<byte> globals, byte[] expected, ImageSize size, CancellationToken token)
    {
        var actual = new byte[expected.Length];
        Jbig2Images.DecodeEmbeddedBilevel(page.WrittenSpan, globals.WrittenSpan, size, actual, token);
        var stride = BilevelBitmap.GetStride(size.Width);
        const int Bits = PackedRegionRows.BytePixels;
        var mask = (byte)(byte.MaxValue << (-size.Width & (Bits - 1)));
        for (var offset = stride - 1; offset < expected.Length; offset += stride)
        {
            actual[offset] |= (byte)(expected[offset] & ~mask);
        }

        return actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Gets the type of the one bitmap region following the page information.</summary>
    /// <param name="page">The selected page.</param>
    /// <param name="token">Cancels segment reading.</param>
    /// <returns>The bitmap segment type, or zero for a page with no bitmap.</returns>
    private static byte RegionType(ArrayBufferWriter<byte> page, CancellationToken token)
    {
        var reader = new Jbig2SegmentReader(page.WrittenSpan, embedded: true, token);
        return reader.TryRead(out _, token) && reader.TryRead(out var region, token) ? region.Type : (byte)0;
    }

    /// <summary>A generated pair of images with the same geometry.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Seed">The seed for the noisy page.</param>
    private readonly record struct Sample(ImageSize Size, int Seed);
}
