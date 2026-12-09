// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks glyph matching among colliding candidates and the mapping of many representatives.</summary>
public sealed class Jbig2LossyGlyphsTests
{
    /// <summary>The width of a full byte of samples.</summary>
    private const int FullWidth = 8;

    /// <summary>The width of the glyph of another size.</summary>
    private const int ShortWidth = 4;

    /// <summary>The arena offset of the first candidate.</summary>
    private const int First = 1;

    /// <summary>The number two, as a chain link.</summary>
    private const int Two = 2;

    /// <summary>The number three, as a chain link.</summary>
    private const int Three = 3;

    /// <summary>The number of representatives, which is more than the stack buffers hold.</summary>
    private const int ManyRepresentatives = 130;

    /// <summary>The greatest accepted difference between glyphs.</summary>
    private const int Limit = 3;

    /// <summary>The ink count of the glyph being matched.</summary>
    private const int Ink = 4;

    /// <summary>The ink count of the matching candidate.</summary>
    private const int CloseInk = 5;

    /// <summary>The ink count of a candidate beyond the accepted difference.</summary>
    private const int FarInk = 8;

    /// <summary>The ink count above the group range.</summary>
    private const int HighInk = 10;

    /// <summary>The smallest ink count of the group.</summary>
    private const int GroupMinimum = 1;

    /// <summary>The largest ink count of the group.</summary>
    private const int GroupMaximum = 9;

    /// <summary>The identifier of the candidate at the end of the chain.</summary>
    private const int LastIdentifier = 4;

    /// <summary>The first packed byte of the glyph being matched, which has four black samples.</summary>
    private const byte Original = 0x0F;

    /// <summary>The first packed byte of the near candidate, which has five black samples.</summary>
    private const byte Close = 0x1F;

    /// <summary>Skips chained candidates of another size or ink range and finds the near one at the end of the chain.</summary>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>A task that completes after the match is checked.</returns>
    [Test]
    public async Task FindInGroup_CollidingCandidates_SkipsToTheNearGlyph(CancellationToken cancellationToken)
    {
        byte[] bitmaps = [Original, Close, 0, 0, 0];
        var size = new ImageSize(FullWidth, 1);
        var other = new ImageSize(ShortWidth, 1);
        SharedSymbol[] symbols =
        [
            new(size, First, 1, -1),
            new(size, First + 1, 1, 0),
            new(size, First + Two, 1, 1),
            new(size, First + Three, 1, Two),
            new(other, First + Three, 1, Three),
        ];
        int[] densities = [CloseInk, FarInk, HighInk, 0, Ink];
        var group = new LossyGlyphs.GlyphGroup(LastIdentifier, GroupMinimum, GroupMaximum);
        var best = LossyGlyphs.FindInGroup(
            bitmaps,
            new(size, 0, 1, -1),
            new(size, Ink),
            group,
            new(symbols, densities),
            new(-1, Limit),
            cancellationToken);
        await Assert.That(best.Identifier).IsEqualTo(0);
    }

    /// <summary>Maps a block of representatives larger than the stack buffer back to the original order.</summary>
    /// <param name="cancellationToken">Cancels the mapping.</param>
    /// <returns>A task that completes after the mapping is checked.</returns>
    [Test]
    public async Task Resolve_ManyRepresentatives_MapsEveryGlyph(CancellationToken cancellationToken)
    {
        var replacements = new GlyphReplacement[ManyRepresentatives];
        var identifiers = new int[ManyRepresentatives];
        for (var index = 0; index < ManyRepresentatives; index++)
        {
            replacements[index] = new(index, 0);
            identifiers[index] = ManyRepresentatives - index;
        }

        replacements[1] = new(~0, 0);
        LossyGlyphs.Resolve(replacements, identifiers, ManyRepresentatives, cancellationToken);
        await Assert.That(identifiers[0]).IsEqualTo(ManyRepresentatives);
        await Assert.That(identifiers[1]).IsEqualTo(ManyRepresentatives);
        await Assert.That(identifiers[ManyRepresentatives - 1]).IsEqualTo(1);
    }
}
