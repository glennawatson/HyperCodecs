// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks how arcs turn into points.</summary>
public sealed class SvgCurvesTests
{
    /// <summary>The end of the test arcs.</summary>
    private static readonly Vector2 End = new(10, 0);

    /// <summary>Adds nothing when an arc starts where it ends.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Arc_SameEndpoints_AddsNothing()
    {
        var points = new List<Vector2>();

        SvgCurves.Arc(points, new(End, End, new(0x05, 0x05), 0, false, false));

        await Assert.That(points.Count).IsEqualTo(0);
    }

    /// <summary>Draws a straight line when a radius is zero or cannot be used.</summary>
    /// <param name="radiusX">The horizontal radius.</param>
    /// <param name="radiusY">The vertical radius.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0F, 5F)]
    [Arguments(5F, 0F)]
    [Arguments(float.NaN, 5F)]
    [Arguments(float.PositiveInfinity, float.PositiveInfinity)]
    public async Task Arc_UnusableRadius_AddsOnlyTheEndpoint(float radiusX, float radiusY)
    {
        var points = new List<Vector2>();

        SvgCurves.Arc(points, new(Vector2.Zero, End, new(radiusX, radiusY), 0, false, false));

        await Assert.That(points).IsEquivalentTo([End]);
    }

    /// <summary>Samples arcs in every quadrant with every flag combination.</summary>
    /// <param name="endX">The x of the endpoint.</param>
    /// <param name="endY">The y of the endpoint.</param>
    /// <param name="large">The large-arc flag.</param>
    /// <param name="sweep">The sweep flag.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task Arc_Quadrants_FinishOnTheEndpoint(
        [Matrix(10F, 5F, -10F)] float endX,
        [Matrix(10F, 5F, -10F)] float endY,
        [Matrix(false, true)] bool large,
        [Matrix(false, true)] bool sweep)
    {
        var points = new List<Vector2>();
        var end = new Vector2(endX, endY);

        SvgCurves.Arc(points, new(Vector2.Zero, end, new(0x08, 0x06), 0x0F, large, sweep));

        await Assert.That(points[^1]).IsEqualTo(end);
    }

    /// <summary>Samples every direction of arc and finishes on the endpoint, scaling radii that are too small.</summary>
    /// <param name="radius">The radius.</param>
    /// <param name="large">The large-arc flag.</param>
    /// <param name="sweep">The sweep flag.</param>
    /// <param name="rotation">The ellipse rotation in degrees.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(5F, false, false, 0F)]
    [Arguments(5F, false, true, 0F)]
    [Arguments(5F, true, false, 0F)]
    [Arguments(5F, true, true, 0F)]
    [Arguments(1F, false, true, 0F)]
    [Arguments(1F, true, false, 30F)]
    [Arguments(5F, true, true, 45F)]
    public async Task Arc_Flags_SampleTheEllipse(float radius, bool large, bool sweep, float rotation)
    {
        var points = new List<Vector2>();

        SvgCurves.Arc(points, new(Vector2.Zero, End, new(radius, radius), rotation, large, sweep));

        await Assert.That(points[^1]).IsEqualTo(End);
        await Assert.That(points.Count).IsGreaterThan(1);
    }
}
