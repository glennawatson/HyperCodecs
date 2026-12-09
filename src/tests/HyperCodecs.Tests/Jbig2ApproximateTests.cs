// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks the opt-in glyph difference bound and the T.88 page fidelity flags.</summary>
public sealed class Jbig2ApproximateTests
{
    /// <summary>The location of the eventually-lossless flag in a page information segment.</summary>
    private const int PageFlagsOffset = Jbig2Encoder.SegmentHeaderLength + sizeof(ulong) + sizeof(ulong);

    /// <summary>Checks that a shared refinement reference reconstructs each original glyph across repeated arithmetic codewords.</summary>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The global export count, lossless flags and exact samples.</returns>
    [Test]
    public async Task EncodeRefinedEmbeddedBilevel_SharedVariant_ReconstructsEverySample(CancellationToken token)
    {
        const int Columns = 15;
        const int Rows = 9;
        const int ExportsOffset = Jbig2Encoder.SegmentHeaderLength + sizeof(ushort);
        var size = new ImageSize(Columns * Jbig2ApproximateInput.Cell, Rows * Jbig2ApproximateInput.Cell);
        var common = Jbig2ApproximateInput.Make(size, [0], token);
        Span<byte> variations = stackalloc byte[Columns * Rows];
        variations[0] = 1;
        variations[^1] = 1;
        var variant = Jbig2ApproximateInput.Make(size, variations, token);
        var globals = new ArrayBufferWriter<byte>();
        var commonPage = new ArrayBufferWriter<byte>();
        var variantPage = new ArrayBufferWriter<byte>();
        Jbig2BilevelPage[] pages = [new(common, size, commonPage), new(variant, size, variantPage)];
        var result = SharedBilevelEncoding.Encode(pages, globals, selectSmallest: false, 1, SharedBilevelRefinement.Text, token);

        await Assert.That(result).IsEqualTo(Jbig2BilevelEncoding.SharedLossless);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(globals.WrittenSpan[ExportsOffset..])).IsEqualTo(1U);
        await Assert.That(commonPage.WrittenSpan[PageFlagsOffset] & 1).IsEqualTo(1);
        await Assert.That(variantPage.WrittenSpan[PageFlagsOffset] & 1).IsEqualTo(1);
        await Assert.That(RegionType(variantPage, token)).IsEqualTo(SegmentPayloads.LosslessText);
        await Assert.That(DecodedEquals(commonPage, globals, common, size, token)).IsTrue();
        await Assert.That(DecodedEquals(variantPage, globals, variant, size, token)).IsTrue();

        var sharedLength = globals.WrittenCount + commonPage.WrittenCount + variantPage.WrittenCount;
        globals.ResetWrittenCount();
        commonPage.ResetWrittenCount();
        variantPage.ResetWrittenCount();
        var selected = Jbig2Images.EncodeRefinedEmbeddedBilevel(pages, globals, 1, token);
        await Assert.That(selected).IsNotEqualTo(Jbig2BilevelEncoding.SharedLossy);
        await Assert.That(globals.WrittenCount + commonPage.WrittenCount + variantPage.WrittenCount).IsLessThanOrEqualTo(sharedLength);
        await Assert.That(DecodedEquals(commonPage, globals, common, size, token)).IsTrue();
        await Assert.That(DecodedEquals(variantPage, globals, variant, size, token)).IsTrue();
    }

    /// <summary>Verifies that each exact glyph variant is exported once, then placed without local refinement.</summary>
    /// <param name="token">Cancels source construction and decoding.</param>
    /// <returns>The segment reference, export count and whole-page sample assertions.</returns>
    [Test]
    public async Task EncodeDictionaryRefinedEmbeddedBilevel_SharedVariants_ExportsDistinctExactGlyphs(CancellationToken token)
    {
        const int Columns = 27;
        const int Rows = 17;
        const int CountOffset = sizeof(ushort) + sizeof(ulong);
        const uint TotalExports = 3;
        const uint NewGlyphs = 2;
        const byte SecondVariant = 0x02;
        var size = new ImageSize(Columns * Jbig2ApproximateInput.Cell, Rows * Jbig2ApproximateInput.Cell);
        var common = Jbig2ApproximateInput.Make(size, [0], token);
        var varied = Jbig2ApproximateInput.Make(size, [0, 1, SecondVariant], token);
        var globals = new ArrayBufferWriter<byte>();
        var first = new ArrayBufferWriter<byte>();
        var second = new ArrayBufferWriter<byte>();
        var result = Jbig2Images.EncodeDictionaryRefinedEmbeddedBilevel([new(common, size, first), new(varied, size, second)], globals, 1, token);
        await Assert.That(result).IsEqualTo(Jbig2BilevelEncoding.SharedLossless);

        var reader = new Jbig2SegmentReader(globals.WrittenSpan, embedded: true, token);
        var hasBase = reader.TryRead(out var originals, token);
        var hasRefinements = reader.TryRead(out var refinements, token);
        await Assert.That(hasBase && hasRefinements).IsTrue();
        await Assert.That(refinements.Type).IsEqualTo(SegmentPayloads.SymbolDictionary);
        await Assert.That((uint)globals.WrittenSpan[refinements.ReferenceOffset]).IsEqualTo(originals.Number);
        var counts = globals.WrittenMemory[(refinements.DataOffset + CountOffset)..];
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(counts.Span)).IsEqualTo(TotalExports);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(counts.Span[sizeof(uint)..])).IsEqualTo(NewGlyphs);
        await Assert.That(RegionType(second, token)).IsEqualTo(SegmentPayloads.LosslessText);
        await Assert.That(DecodedEquals(first, globals, common, size, token)).IsTrue();
        await Assert.That(DecodedEquals(second, globals, varied, size, token)).IsTrue();
    }

    /// <summary>Checks that a rare one-pixel variant can merge without allowing a two-pixel transitive change.</summary>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The actual pixels, global export count and wire flags assertions.</returns>
    [Test]
    public async Task EncodeApproximateEmbeddedBilevel_ChainedVariants_MatchesOnlyDirectRepresentatives(CancellationToken token)
    {
        const int Columns = 15;
        const int Rows = 9;
        const byte TwoExtraBits = 0b11;
        const uint Exports = 2;
        var size = new ImageSize(Columns * Jbig2ApproximateInput.Cell, Rows * Jbig2ApproximateInput.Cell);
        var common = Jbig2ApproximateInput.Make(size, [0], token);
        var rare = Jbig2ApproximateInput.Make(size, [1, TwoExtraBits], token);
        var expected = Jbig2ApproximateInput.Make(size, [0, TwoExtraBits], token);
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> commonPage = new();
        ArrayBufferWriter<byte> rarePage = new();
        var result = Jbig2Images.EncodeApproximateEmbeddedBilevel([new(common, size, commonPage), new(rare, size, rarePage)], globals, 1, token);

        const int ExportsOffset = Jbig2Encoder.SegmentHeaderLength + sizeof(ushort);
        await Assert.That(result).IsEqualTo(Jbig2BilevelEncoding.SharedLossy);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(globals.WrittenSpan[ExportsOffset..])).IsEqualTo(Exports);
        await Assert.That(commonPage.WrittenSpan[PageFlagsOffset] & 1).IsEqualTo(1);
        await Assert.That(rarePage.WrittenSpan[PageFlagsOffset] & 1).IsEqualTo(0);
        await Assert.That(RegionType(commonPage, token)).IsEqualTo(SegmentPayloads.LosslessText);
        await Assert.That(RegionType(rarePage, token)).IsEqualTo(SegmentPayloads.ImmediateText);
        await Assert.That(DecodedEquals(commonPage, globals, common, size, token)).IsTrue();
        await Assert.That(DecodedEquals(rarePage, globals, expected, size, token)).IsTrue();
    }

    /// <summary>Checks fidelity marking when a representative adds ink rather than removing it.</summary>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The actual page flags and decoded pixels.</returns>
    [Test]
    public async Task EncodeApproximateEmbeddedBilevel_MergerAddsInk_ReportsLossyPage(CancellationToken token)
    {
        const int Cells = 7;
        var size = new ImageSize(Cells * Jbig2ApproximateInput.Cell, Cells * Jbig2ApproximateInput.Cell);
        var common = Jbig2ApproximateInput.Make(size, [1], token);
        var rare = Jbig2ApproximateInput.Make(size, [0, 1], token);
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> first = new();
        ArrayBufferWriter<byte> second = new();
        var result = Jbig2Images.EncodeApproximateEmbeddedBilevel([new(common, size, first), new(rare, size, second)], globals, 1, token);

        await Assert.That(result).IsEqualTo(Jbig2BilevelEncoding.SharedLossy);
        await Assert.That(first.WrittenSpan[PageFlagsOffset] & 1).IsEqualTo(1);
        await Assert.That(second.WrittenSpan[PageFlagsOffset] & 1).IsEqualTo(0);
        await Assert.That(DecodedEquals(second, globals, common, size, token)).IsTrue();
    }

    /// <summary>Checks that explicitly requesting zero differences behaves exactly like lossless size selection.</summary>
    /// <param name="token">Cancels both encoders.</param>
    /// <returns>The byte comparisons and invalid bound assertion.</returns>
    [Test]
    public async Task EncodeApproximateEmbeddedBilevel_ZeroOrNegativeLimit_PreservesOrRejects(CancellationToken token)
    {
        const int Cells = 5;
        var size = new ImageSize(Cells * Jbig2ApproximateInput.Cell, Cells * Jbig2ApproximateInput.Cell);
        var pixels = Jbig2ApproximateInput.Make(size, [0, 1], token);
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> output = new();
        ArrayBufferWriter<byte> exactGlobals = new();
        ArrayBufferWriter<byte> exact = new();
        await Assert.That(() => Jbig2Images.EncodeApproximateEmbeddedBilevel([new(pixels, size, output)], globals, -1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount + globals.WrittenCount).IsEqualTo(0);
        var result = Jbig2Images.EncodeApproximateEmbeddedBilevel([new(pixels, size, output)], globals, 0, token);
        var usesGlobals = Jbig2Images.EncodeSmallestEmbeddedBilevel([new(pixels, size, exact)], exactGlobals, token);

        await Assert.That(result).IsEqualTo(usesGlobals ? Jbig2BilevelEncoding.SharedLossless : Jbig2BilevelEncoding.Independent);
        await Assert.That(globals.WrittenSpan.SequenceEqual(exactGlobals.WrittenSpan) && output.WrittenSpan.SequenceEqual(exact.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks that an opted-in approximation smaller locally than doubly modified read is not emitted if it cannot pay for globals.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The selected independent result and exact samples.</returns>
    [Test]
    public async Task EncodeApproximateEmbeddedBilevel_SmallPage_ReportsIndependentLosslessOutput(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        byte[] pixels = [0];
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> output = new();
        var result = Jbig2Images.EncodeApproximateEmbeddedBilevel([new(pixels, size, output)], globals, 1, token);

        await Assert.That(result).IsEqualTo(Jbig2BilevelEncoding.Independent);
        await Assert.That(globals.WrittenCount).IsEqualTo(0);
        await Assert.That(DecodedEquals(output, globals, pixels, size, token)).IsTrue();
    }

    /// <summary>Generates varied pages of neighboring symbols and verifies the pixel budget on every cell.</summary>
    /// <param name="token">Cancels all generated cases.</param>
    [Test]
    public void EncodeApproximateEmbeddedBilevel_GeneratedLimits_RespectsEveryGlyphBudget(CancellationToken token)
    {
        const int MaximumCells = 6;
        const int MaximumDifference = 3;
        const int Cases = 70;
        Gen.Select(
                Gen.Int[1, MaximumCells],
                Gen.Int[1, MaximumCells],
                Gen.Int[0, MaximumDifference],
                Gen.Int,
                static (width, height, limit, seed) => new Sample(new(width * Jbig2ApproximateInput.Cell, height * Jbig2ApproximateInput.Cell), limit, seed))
            .Sample(sample => Verify(sample, token), iter: Cases, threads: 1);
    }

    /// <summary>Checks the per-placement budget and the flag against reconstructed samples.</summary>
    /// <param name="sample">The test geometry, pixel budget and entropy seed.</param>
    /// <param name="token">Cancels the sample.</param>
    /// <returns>Whether the actual output agrees with the limit and flags.</returns>
    private static bool Verify(Sample sample, CancellationToken token)
    {
        var (size, limit, seed) = sample;
        const int Kinds = 5;
        const int Variants = 7;
        Span<byte> patterns = stackalloc byte[Variants];
        new SeededRandom(seed).NextBytes(patterns);
        for (var index = 0; index < patterns.Length; index++)
        {
            patterns[index] %= Kinds;
        }

        var pixels = Jbig2ApproximateInput.Make(size, patterns, token);
        ArrayBufferWriter<byte> globals = new();
        ArrayBufferWriter<byte> output = new();
        var result = Jbig2Images.EncodeApproximateEmbeddedBilevel([new(pixels, size, output)], globals, limit, token);
        var decoded = new byte[pixels.Length];
        Jbig2Images.DecodeEmbeddedBilevel(output.WrittenSpan, globals.WrittenSpan, size, decoded, token);
        var exact = Jbig2ApproximateInput.Within(pixels, decoded, size, 0, token);
        return (result != Jbig2BilevelEncoding.SharedLossy) == exact
            && ((output.WrittenSpan[PageFlagsOffset] & 1) != 0) == exact
            && Jbig2ApproximateInput.Within(pixels, decoded, size, limit, token);
    }

    /// <summary>Decodes a page and compares its visible samples to a reference.</summary>
    /// <param name="page">The local coded segments.</param>
    /// <param name="globals">The optional global dictionary.</param>
    /// <param name="expected">The expected PDF samples.</param>
    /// <param name="size">The visible geometry.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>True if the pixels agree.</returns>
    private static bool DecodedEquals(ArrayBufferWriter<byte> page, ArrayBufferWriter<byte> globals, byte[] expected, ImageSize size, CancellationToken token)
    {
        var decoded = new byte[expected.Length];
        Jbig2Images.DecodeEmbeddedBilevel(page.WrittenSpan, globals.WrittenSpan, size, decoded, token);
        var stride = BilevelBitmap.GetStride(size.Width);
        const int Bits = PackedRegionRows.BytePixels;
        var mask = (byte)(byte.MaxValue << (-size.Width & (Bits - 1)));
        for (var last = stride - 1; last < expected.Length; last += stride)
        {
            decoded[last] |= (byte)(expected[last] & ~mask);
        }

        return expected.AsSpan().SequenceEqual(decoded);
    }

    /// <summary>Gets the type of the local bitmap segment.</summary>
    /// <param name="page">The encoded local output.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The bitmap segment type, or zero when absent.</returns>
    private static byte RegionType(ArrayBufferWriter<byte> page, CancellationToken token)
    {
        var reader = new Jbig2SegmentReader(page.WrittenSpan, embedded: true, token);
        return reader.TryRead(out _, token) && reader.TryRead(out var region, token) ? region.Type : (byte)0;
    }

    /// <summary>The generated parameters of one approximation trial.</summary>
    /// <param name="Size">The visible raster dimensions.</param>
    /// <param name="Limit">The maximum per-glyph pixel changes.</param>
    /// <param name="Seed">The random glyph variant seed.</param>
    private readonly record struct Sample(ImageSize Size, int Limit, int Seed);
}
