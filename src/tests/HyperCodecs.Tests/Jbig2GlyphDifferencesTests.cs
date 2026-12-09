// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks glyph bit counting through the portable and Arm vector paths.</summary>
public sealed class Jbig2GlyphDifferencesTests
{
    /// <summary>A bound that no test distance reaches.</summary>
    private const int NoLimit = int.MaxValue / 2;

    /// <summary>The byte pattern multiplier used to build different glyphs.</summary>
    private const int Spread = 37;

    /// <summary>The seed of the first glyph.</summary>
    private const int FirstSeed = 1;

    /// <summary>The seed of the second glyph.</summary>
    private const int SecondSeed = 2;

    /// <summary>The length of the glyph that holds several vectors and a remainder.</summary>
    private const int LongGlyph = 64;

    /// <summary>The length of the glyph that is not a multiple of eight.</summary>
    private const int OddGlyph = 13;

    /// <summary>The seed of the ink glyph.</summary>
    private const int InkSeed = 5;

    /// <summary>Compares the sixteen-byte path and the full count with a plain loop for several lengths.</summary>
    /// <param name="length">The glyph length in bytes.</param>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>A task that completes after both counts are compared.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(7)]
    [Arguments(16)]
    [Arguments(17)]
    [Arguments(40)]
    [Arguments(65)]
    public async Task Count_MatchesPlainLoop(int length, CancellationToken cancellationToken)
    {
        var left = Glyph(length, FirstSeed);
        var right = Glyph(length, SecondSeed);
        var expected = Reference(left, right);
        await Assert.That(GlyphDifferences.Count(left, right, NoLimit, cancellationToken)).IsEqualTo(expected);

        ReadOnlySpan<byte> remainingLeft = left;
        ReadOnlySpan<byte> remainingRight = right;
        var vectorCount = GlyphDifferences.CountArm(ref remainingLeft, ref remainingRight, NoLimit, cancellationToken);
        await Assert.That(vectorCount + Reference(remainingLeft.ToArray(), remainingRight.ToArray())).IsEqualTo(expected);
    }

    /// <summary>Stops the vector count once the bound is passed.</summary>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    /// <returns>A task that completes after the count is checked.</returns>
    [Test]
    public async Task CountArm_StopsAfterLimit(CancellationToken cancellationToken)
    {
        var left = Glyph(LongGlyph, 0);
        var right = new byte[left.Length];
        ReadOnlySpan<byte> remainingLeft = left;
        ReadOnlySpan<byte> remainingRight = right;
        _ = GlyphDifferences.CountArm(ref remainingLeft, ref remainingRight, 0, cancellationToken);
        var remaining = remainingLeft.Length;
        await Assert.That(remaining).IsLessThan(left.Length);
        await Assert.That(remaining).IsGreaterThan(0);
    }

    /// <summary>Counts the ink of glyphs whose length is not a multiple of eight.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task that completes after the count is checked.</returns>
    [Test]
    public async Task CountInk_MatchesPlainLoop(CancellationToken cancellationToken)
    {
        var glyph = Glyph(OddGlyph, InkSeed);
        await Assert.That(GlyphDifferences.CountInk(glyph, cancellationToken)).IsEqualTo(Reference(glyph, new byte[glyph.Length]));
    }

    /// <summary>Counts the differing bits with a plain loop.</summary>
    /// <param name="left">The first glyph.</param>
    /// <param name="right">The second glyph.</param>
    /// <returns>The number of differing bits.</returns>
    private static int Reference(byte[] left, byte[] right)
    {
        var count = 0;
        for (var index = 0; index < left.Length; index++)
        {
            count += int.PopCount(left[index] ^ right[index]);
        }

        return count;
    }

    /// <summary>Builds a glyph whose bytes depend on the seed.</summary>
    /// <param name="length">The byte length.</param>
    /// <param name="seed">The pattern seed.</param>
    /// <returns>The glyph.</returns>
    private static byte[] Glyph(int length, int seed)
    {
        var glyph = new byte[length];
        for (var index = 0; index < length; index++)
        {
            glyph[index] = (byte)((index * Spread) + seed);
        }

        return glyph;
    }
}
