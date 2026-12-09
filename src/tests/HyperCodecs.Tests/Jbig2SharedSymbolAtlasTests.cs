// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks glyph interning when different glyphs share a hash, and the reuse of solid rectangles.</summary>
public sealed class Jbig2SharedSymbolAtlasTests
{
    /// <summary>A hash that every glyph of the collision test shares.</summary>
    private const uint SharedHash = 7;

    /// <summary>The initial size of the bitmap arena.</summary>
    private const int Arena = 64;

    /// <summary>The width of a glyph with partial padding bits.</summary>
    private const int PartialWidth = 9;

    /// <summary>The width of a glyph with no padding bits.</summary>
    private const int FullWidth = 8;

    /// <summary>The width of a glyph of another size.</summary>
    private const int WideWidth = 16;

    /// <summary>The height of the solid rectangles.</summary>
    private const int Rows = 2;

    /// <summary>The identifier of the second glyph.</summary>
    private const int Second = 1;

    /// <summary>The identifier of the third glyph.</summary>
    private const int Third = 2;

    /// <summary>Keeps glyphs with equal hashes apart and finds each again by its pixels.</summary>
    /// <param name="cancellationToken">Cancels interning.</param>
    /// <returns>A task that completes after the identifiers are compared.</returns>
    [Test]
    public async Task Intern_GlyphsWithEqualHash_AreKeptApart(CancellationToken cancellationToken)
    {
        var result = InternColliding(cancellationToken);
        await Assert.That(result.First).IsEqualTo(0);
        await Assert.That(result.Second).IsEqualTo(Second);
        await Assert.That(result.Third).IsEqualTo(Third);
        await Assert.That(result.SecondAgain).IsEqualTo(Second);
        await Assert.That(result.FirstAgain).IsEqualTo(0);
        await Assert.That(result.Wider).IsEqualTo(Third + 1);
        await Assert.That(result.WiderAgain).IsEqualTo(result.Wider);
        await Assert.That(result.SymbolCount).IsEqualTo(result.Wider + 1);
    }

    /// <summary>Returns the retained glyph for a second request of the same solid size, and a new one for another size.</summary>
    /// <param name="cancellationToken">Cancels interning.</param>
    /// <returns>A task that completes after the identifiers are compared.</returns>
    [Test]
    public async Task InternSolid_SameSizeTwice_ReusesTheGlyph(CancellationToken cancellationToken)
    {
        var result = InternSolids(cancellationToken);
        await Assert.That(result.Again).IsEqualTo(result.First);
        await Assert.That(result.Other).IsNotEqualTo(result.First);
    }

    /// <summary>Interns glyphs that share a hash, then interns some of them again.</summary>
    /// <param name="cancellationToken">Cancels interning.</param>
    /// <returns>The identifier of each request and the final symbol count.</returns>
    /// <remarks>The atlas is a ref struct, so the work runs here and the awaiting test only sees the identifiers.</remarks>
    private static CollidingIdentifiers InternColliding(CancellationToken cancellationToken)
    {
        var size = new ImageSize(FullWidth, 1);
        var wide = new ImageSize(WideWidth, 1);
        var atlas = new SharedSymbolAtlas(Arena);
        try
        {
            var first = atlas.Intern(SharedHash, size, [0x01], cancellationToken);
            var second = atlas.Intern(SharedHash, size, [0x02], cancellationToken);
            var third = atlas.Intern(SharedHash, size, [0x04], cancellationToken);
            var secondAgain = atlas.Intern(SharedHash, size, [0x02], cancellationToken);
            var firstAgain = atlas.Intern(SharedHash, size, [0x01], cancellationToken);
            var wider = atlas.Intern(SharedHash, wide, [0x01, 0x00], cancellationToken);
            var widerAgain = atlas.Intern(SharedHash, wide, [0x01, 0x00], cancellationToken);
            return new(first, second, third, secondAgain, firstAgain, wider, widerAgain, atlas.Symbols.Length);
        }
        finally
        {
            atlas.Release();
        }
    }

    /// <summary>Interns a solid rectangle twice, then one of another size.</summary>
    /// <param name="cancellationToken">Cancels interning.</param>
    /// <returns>The identifier of each request.</returns>
    /// <remarks>The atlas is a ref struct, so the work runs here and the awaiting test only sees the identifiers.</remarks>
    private static SolidIdentifiers InternSolids(CancellationToken cancellationToken)
    {
        var atlas = new SharedSymbolAtlas(Arena);
        try
        {
            var partial = new ImageSize(PartialWidth, Rows);
            var first = atlas.InternSolid(partial, new byte[BilevelBitmap.GetLength(partial)], cancellationToken);
            var again = atlas.InternSolid(partial, new byte[BilevelBitmap.GetLength(partial)], cancellationToken);
            var full = new ImageSize(FullWidth, Rows);
            var other = atlas.InternSolid(full, new byte[BilevelBitmap.GetLength(full)], cancellationToken);
            return new(first, again, other);
        }
        finally
        {
            atlas.Release();
        }
    }

    /// <summary>The identifiers returned by the hash collision requests.</summary>
    /// <param name="First">The first glyph.</param>
    /// <param name="Second">The second glyph.</param>
    /// <param name="Third">The third glyph.</param>
    /// <param name="SecondAgain">The second glyph requested again.</param>
    /// <param name="FirstAgain">The first glyph requested again.</param>
    /// <param name="Wider">The glyph of another size.</param>
    /// <param name="WiderAgain">The glyph of another size requested again.</param>
    /// <param name="SymbolCount">The number of symbols the atlas holds at the end.</param>
    private readonly record struct CollidingIdentifiers(int First, int Second, int Third, int SecondAgain, int FirstAgain, int Wider, int WiderAgain, int SymbolCount);

    /// <summary>The identifiers returned by the solid rectangle requests.</summary>
    /// <param name="First">The first rectangle.</param>
    /// <param name="Again">The same rectangle requested again.</param>
    /// <param name="Other">The rectangle of another size.</param>
    private readonly record struct SolidIdentifiers(int First, int Again, int Other);
}
