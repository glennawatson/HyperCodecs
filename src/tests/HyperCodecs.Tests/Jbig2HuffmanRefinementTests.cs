// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks Huffman text with both refinement templates and independently generated glyph rasters.</summary>
public sealed class Jbig2HuffmanRefinementTests
{
    /// <summary>Checks that Huffman decoding resumes at the next symbol and the statistics survive between refinements.</summary>
    /// <param name="compact">Whether the compact refinement template is selected.</param>
    /// <param name="custom">Whether to select custom displacement and length tables.</param>
    /// <param name="wide">Whether the standard deltas use the wide-range table.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The exact packed raster assertion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, false)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(false, true, true)]
    [Arguments(true, false, true)]
    public async Task Decode_HuffmanAndArithmeticBlocks_ComposesRefinedAndDirectGlyphs(bool compact, bool custom, bool wide, CancellationToken token)
    {
        const int Count = 4;
        var options = new Jbig2HuffmanRefinementInputOptions(Count, compact, custom, 0, 0) { WideDeltas = wide };
        var input = Jbig2HuffmanRefinementInput.Build(options, token);
        await Assert.That(Matches(input, token)).IsTrue();
    }

    /// <summary>Checks that an arithmetic block cannot omit required data or extend into the next Huffman field.</summary>
    /// <param name="lengthDelta">The change in the declared arithmetic block length.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The invalid-length assertion.</returns>
    [Test]
    [Arguments(-2)]
    [Arguments(7)]
    public async Task Decode_HuffmanRefinementHasInvalidLength_RejectsTheBlock(int lengthDelta, CancellationToken token)
    {
        var input = Jbig2HuffmanRefinementInput.Build(new(1, true, false, 0, lengthDelta), token);
        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a continued strip that has already reached its declared instance count.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The invalid-strip assertion.</returns>
    [Test]
    public async Task Decode_ExtraHuffmanSymbolDelta_RejectsTheStrip(CancellationToken token)
    {
        const byte WithoutEndOfStrip = 0x30;
        var input = Jbig2HuffmanRefinementInput.Build(new(1, true, false, 0, 0), token);
        input.Page[^1] = WithoutEndOfStrip;
        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects refinement selectors that are reserved or have no matching table reference.</summary>
    /// <param name="flags">The first byte of the two-byte Huffman table selectors.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The invalid selector assertion.</returns>
    [Test]
    [Arguments((byte)0x80)]
    [Arguments((byte)0x08)]
    [Arguments((byte)0x40)]
    public async Task Decode_HuffmanRefinementSelectorIsInvalid_RejectsTheSegment(byte flags, CancellationToken token)
    {
        var input = Jbig2HuffmanRefinementInput.Build(new(1, true, false, 0, 0), token);
        var segments = new Jbig2SegmentReader(input.Page, true, token);
        while (segments.TryRead(out var segment, token))
        {
            if (segment.Type == SegmentPayloads.ImmediateText)
            {
                input.Page[segment.DataOffset + SegmentPayloads.GenericFlagsOffset + sizeof(ushort)] = flags;
            }
        }

        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks mixed strip and arithmetic framing over generated glyph sequences.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    [Test]
    public void Decode_GeneratedHuffmanRefinements_MatchPackedPixels(CancellationToken token)
    {
        const int Cases = 80;
        const int LargestCount = 25;
        const int LargestSeed = 127;
        Gen.Select(
                Gen.Int[1, LargestCount],
                Gen.Bool,
                Gen.Bool,
                Gen.Int[0, LargestSeed],
                static (count, compact, custom, seed) => new Jbig2HuffmanRefinementInputOptions(count, compact, custom, seed, 0))
            .Sample(options => Matches(Jbig2HuffmanRefinementInput.Build(options, token), token), iter: Cases, threads: 1);
    }

    /// <summary>Compares the decoder's packed output with the known pixel placements.</summary>
    /// <param name="input">The encoded page and expected pixels.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether all samples match.</returns>
    private static bool Matches(Jbig2HuffmanRefinementFixture input, CancellationToken token)
    {
        var output = new byte[input.Pixels.Length];
        Jbig2Images.DecodeEmbeddedBilevel(input.Page, [], input.Size, output, token);
        return output.AsSpan().SequenceEqual(input.Pixels);
    }
}
