// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4SpriteMath"/>.</summary>
public sealed class Mpeg4SpriteMathTests
{
    /// <summary>The width and height of the pictures the tests warp.</summary>
    private const int Side = 16;

    /// <summary>The half sample warp accuracy code, where one vector step is half a sample.</summary>
    private const int HalfAccuracy = 0;

    /// <summary>The quarter sample warp accuracy code.</summary>
    private const int QuarterAccuracy = 1;

    /// <summary>The number of vector steps in a sample at quarter sample accuracy.</summary>
    private const int QuarterSteps = 4;

    /// <summary>The horizontal displacement of the first warping point.</summary>
    private const int FirstX = 4;

    /// <summary>The vertical displacement of the first warping point.</summary>
    private const int FirstY = -2;

    /// <summary>The luminance offset the first point gives at quarter sample accuracy.</summary>
    private const int LumaX = 8;

    /// <summary>The luminance offset the first point gives vertically.</summary>
    private const int LumaY = -4;

    /// <summary>The chrominance offset the first point gives.</summary>
    private const int ChromaX = 4;

    /// <summary>The chrominance offset the first point gives vertically.</summary>
    private const int ChromaY = -2;

    /// <summary>The displacement that moves a point in a way a translation cannot.</summary>
    private const int Stretch = 8;

    /// <summary>The number of warping points that remain after a warp is found to be a translation.</summary>
    private const int TranslationPoints = 1;

    /// <summary>The number of fractional bits of a general warp.</summary>
    private const int GeneralShift = 16;

    /// <summary>The number of warping points of a rotation and zoom.</summary>
    private const int TwoPoints = 2;

    /// <summary>The number of warping points of a general affine warp.</summary>
    private const int ThreePoints = 3;

    /// <summary>A displacement that overflows the integer range.</summary>
    private const int Huge = 1 << 24;

    /// <summary>The widest picture a layer can code.</summary>
    private const int WidestPicture = 8191;

    /// <summary>Checks that a warp with no points is the identity translation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_NoPoints_IsTheIdentityTranslation()
    {
        var scale = Mpeg4SpriteScale.Create(Side, Side, QuarterAccuracy);

        var warp = Mpeg4SpriteMath.Compute(scale, 0, default);

        await Assert.That(warp.WarpPoints).IsEqualTo(TranslationPoints);
        await Assert.That(warp.LumaOffsetX).IsEqualTo(0);
        await Assert.That(warp.ColumnDeltaX).IsEqualTo(QuarterSteps);
        await Assert.That(warp.RowDeltaY).IsEqualTo(QuarterSteps);
    }

    /// <summary>Checks that one warping point gives a translation in luminance and half that in chrominance.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Compute_OnePoint_IsATranslation()
    {
        var scale = Mpeg4SpriteScale.Create(Side, Side, QuarterAccuracy);

        var warp = Mpeg4SpriteMath.Compute(scale, 1, new(FirstX, FirstY, 0, 0, 0, 0));

        await Assert.That(warp.WarpPoints).IsEqualTo(TranslationPoints);
        await Assert.That(warp.LumaOffsetX).IsEqualTo(LumaX);
        await Assert.That(warp.LumaOffsetY).IsEqualTo(LumaY);
        await Assert.That(warp.ChromaOffsetX).IsEqualTo(ChromaX);
        await Assert.That(warp.ChromaOffsetY).IsEqualTo(ChromaY);
    }

    /// <summary>Checks that two and three points that do not move are found to be translations.</summary>
    /// <param name="points">The number of warping points.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TwoPoints)]
    [Arguments(ThreePoints)]
    public async Task Compute_PointsThatDoNotMove_AreTranslations(int points)
    {
        var scale = Mpeg4SpriteScale.Create(Side, Side, HalfAccuracy);

        var warp = Mpeg4SpriteMath.Compute(scale, points, default);

        await Assert.That(warp.WarpPoints).IsEqualTo(TranslationPoints);
        await Assert.That(warp.LumaOffsetX).IsEqualTo(0);
    }

    /// <summary>Checks that points that move give a warp with 16 fractional bits.</summary>
    /// <param name="points">The number of warping points.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TwoPoints)]
    [Arguments(ThreePoints)]
    public async Task Compute_PointsThatMove_GiveAGeneralWarp(int points)
    {
        var scale = Mpeg4SpriteScale.Create(Side, Side, QuarterAccuracy);

        var warp = Mpeg4SpriteMath.Compute(scale, points, new(0, 0, Stretch, 0, 0, Stretch));

        await Assert.That(warp.WarpPoints).IsEqualTo(points);
        await Assert.That(warp.LumaShift).IsEqualTo(GeneralShift);
        await Assert.That(warp.ChromaShift).IsEqualTo(GeneralShift);
    }

    /// <summary>Checks that warps whose values leave the integer range are refused.</summary>
    /// <param name="points">The number of warping points.</param>
    /// <param name="size">The picture width and height.</param>
    /// <param name="first">The displacement of the first point.</param>
    /// <param name="second">The displacement of the second point.</param>
    /// <param name="third">The displacement of the third point.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TwoPoints, Side, 0, Huge, 0)]
    [Arguments(ThreePoints, Side, 0, 0, Huge)]
    [Arguments(ThreePoints, Side, 0, Huge, Huge)]
    [Arguments(ThreePoints, WidestPicture, 0, 1, 0)]
    public async Task Compute_OverflowingWarp_ThrowsInvalidData(int points, int size, int first, int second, int third)
    {
        var scale = Mpeg4SpriteScale.Create(size, size, HalfAccuracy);

        await Assert.That(() => Mpeg4SpriteMath.Compute(scale, points, new(first, first, second, second, third, third))).Throws<InvalidDataException>();
    }
}
