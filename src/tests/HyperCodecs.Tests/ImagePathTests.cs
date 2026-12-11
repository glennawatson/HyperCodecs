// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks the path builder's contour, curve and transform geometry.</summary>
public sealed class ImagePathTests
{
    /// <summary>The width and height of the polygons and curves.</summary>
    private const int Side = 8;

    /// <summary>The middle of an edge.</summary>
    private const int HalfSide = Side / 2;

    /// <summary>The number of straight pieces of a single open line when the path closes it.</summary>
    private const int ClosedLineSegments = 2;

    /// <summary>The number of edges of a rectangle.</summary>
    private const int RectangleEdges = 4;

    /// <summary>Checks that starting a new contour closes the old one and that closing twice adds no segment.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task MoveTo_ClosesOnlyThePreviousContour()
    {
        var corner = new Vector2(Side, 0);
        var path = new ImagePath().MoveTo(Vector2.Zero).LineTo(Vector2.UnitX).MoveTo(corner);
        await Assert.That(path.SegmentCount).IsEqualTo(ClosedLineSegments);
        _ = path.LineTo(corner + Vector2.UnitY).Close().Close();
        var segments = path.GetSegments().ToArray();
        ImagePathSegment[] expected =
        [
            new(Vector2.Zero, Vector2.UnitX),
            new(Vector2.UnitX, Vector2.Zero),
            new(corner, corner + Vector2.UnitY),
            new(corner + Vector2.UnitY, corner)
        ];
        await Assert.That(segments.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the exact midpoint of a quadratic and the endpoints of a cubic.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Curves_RespectTheirControlPointsAndReturnToTheStart()
    {
        var end = new Vector2(Side, 0);
        var path = new ImagePath().MoveTo(Vector2.Zero).QuadraticTo(new(HalfSide, Side), end);
        var quadratic = path.GetSegments().ToArray();
        await Assert.That(Array.Exists(quadratic, static segment => segment.To == new Vector2(HalfSide, HalfSide))).IsTrue();
        await Assert.That(quadratic[^1]).IsEqualTo(new(end, Vector2.Zero));

        path.Clear();
        _ = path.CubicTo(new(0, Side), new(Side, Side), end);
        var cubic = path.GetSegments().ToArray();
        await Assert.That(cubic[0].From).IsEqualTo(Vector2.Zero);
        await Assert.That(Array.Exists(cubic, static segment => segment.To.Y > HalfSide)).IsTrue();
        await Assert.That(cubic[^1]).IsEqualTo(new(end, Vector2.Zero));
    }

    /// <summary>Checks that an overflowing curvature estimate falls back to a straight line.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task QuadraticTo_OverflowingCurvatureStillReachesTheEnd()
    {
        var path = new ImagePath().QuadraticTo(new(0, float.MaxValue), Vector2.UnitX);
        var segments = path.GetSegments().ToArray();
        await Assert.That(segments.Length).IsEqualTo(ClosedLineSegments);
        await Assert.That(segments[0]).IsEqualTo(new(Vector2.Zero, Vector2.UnitX));
    }

    /// <summary>Checks the square fallback and the bound on a radius larger than the available space.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task RoundedRectangle_ClampsRadiusAndKeepsTheExtents()
    {
        var size = new Vector2(Side, Side);
        var path = new ImagePath().AddRoundedRectangle(Vector2.Zero, size, 0);
        await Assert.That(path.GetSegments().Length).IsEqualTo(RectangleEdges);
        path.Clear();
        _ = path.AddRoundedRectangle(Vector2.Zero, size, Side);
        var segments = path.GetSegments().ToArray();
        await Assert.That(segments[0].From).IsEqualTo(new(HalfSide, 0));
        await Assert.That(segments.Max(static segment => segment.To.X)).IsEqualTo((float)Side);
        await Assert.That(segments.Max(static segment => segment.To.Y)).IsEqualTo((float)Side);
        await Assert.That(segments[^1].To).IsEqualTo(segments[0].From);
    }

    /// <summary>Checks that an empty polygon is a no-op and that adding a transformed path does not alter its source.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task AddPath_TransformsEndpointsWithoutMutatingTheSource()
    {
        var source = new ImagePath().AddPolygon([]).AddRectangle(Vector2.Zero, Vector2.One);
        var shift = new Vector2(Side, HalfSide);
        var target = new ImagePath().AddPath(source, Matrix3x2.CreateTranslation(shift));
        var originals = source.GetSegments().ToArray();
        var translated = target.GetSegments().ToArray();
        await Assert.That(originals.Length).IsEqualTo(RectangleEdges);
        await Assert.That(originals[0].From).IsEqualTo(Vector2.Zero);
        await Assert.That(translated.SequenceEqual(originals.Select(segment => new ImagePathSegment(segment.From + shift, segment.To + shift)))).IsTrue();
    }
}
