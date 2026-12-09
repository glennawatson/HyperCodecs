// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the stroke join shapes.</summary>
public sealed class SvgStrokeTests
{
    /// <summary>The miter limit used by the join tests.</summary>
    private const float MiterLimit = 4;

    /// <summary>A direction that almost reverses the incoming direction.</summary>
    private const float AlmostReversed = 1e-4F;

    /// <summary>The cosine of the second edge direction.</summary>
    private const float Cosine = 0.6F;

    /// <summary>The sine of the second edge direction.</summary>
    private const float Sine = 0.8F;

    /// <summary>A radius so small that the join wedge has no area.</summary>
    private const float TinyRadius = 1e-23F;

    /// <summary>Gets the pixel samples at the origin.</summary>
    private static SvgSamples Origin => SvgSamples.Pixel(0, 0);

    /// <summary>Covers nothing when the two edges nearly double back on each other.</summary>
    /// <param name="miter">Whether the join is a miter rather than a bevel.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task JoinDirections_NearlyReversedEdges_CoverNothingBeyondTheBevel(bool miter)
    {
        var style = new SvgStrokeStyle(SvgLineCap.Butt, miter ? SvgLineJoin.Miter : SvgLineJoin.Bevel, MiterLimit);

        var mask = SvgStroke.JoinDirections(Vector2.UnitX, Vector2.Zero, new(-1, AlmostReversed), Origin, 1, style);

        await Assert.That(mask & ~SvgSamples.AllLanes).IsEqualTo(0U);
    }

    /// <summary>Covers nothing when the wedge between the strips has no area.</summary>
    /// <param name="miter">Whether the join is a miter rather than a bevel.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task JoinDirections_ZeroAreaWedge_CoversNothing(bool miter)
    {
        var style = new SvgStrokeStyle(SvgLineCap.Butt, miter ? SvgLineJoin.Miter : SvgLineJoin.Bevel, MiterLimit);

        var mask = SvgStroke.JoinDirections(Vector2.UnitX, Vector2.Zero, new(Cosine, Sine), Origin, TinyRadius, style);

        await Assert.That(mask).IsEqualTo(0U);
    }
}
