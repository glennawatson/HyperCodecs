// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>Tests sample coverage for uniform-width SVG strokes.</summary>
internal static class SvgStroke
{
    /// <summary>Finds sample lanes covered by the union of the stroke segments and their caps.</summary>
    /// <param name="contours">The outlines in their untransformed user coordinates.</param>
    /// <param name="samples">The local pixel samples.</param>
    /// <param name="radius">Half the stroke width.</param>
    /// <param name="style">The cap, join and miter-limit settings.</param>
    /// <returns>The lane mask covered by the stroke.</returns>
    internal static uint Coverage(List<SvgContour>? contours, SvgSamples samples, float radius, SvgStrokeStyle style)
    {
        var mask = 0U;
        foreach (var contour in CollectionsMarshal.AsSpan(contours))
        {
            mask |= Contour(CollectionsMarshal.AsSpan(contour.Points), contour.Closed, samples, radius, style);
        }

        return mask;
    }

    /// <summary>Tests a subpath, capping its ends only when open.</summary>
    /// <param name="points">The points of the open or closed subpath.</param>
    /// <param name="closed">Whether to connect the last point to the first.</param>
    /// <param name="samples">The locations to test.</param>
    /// <param name="radius">Half the stroke width.</param>
    /// <param name="style">The current stroke style.</param>
    /// <returns>The lanes covered by the subpath's stroke.</returns>
    internal static uint Contour(ReadOnlySpan<Vector2> points, bool closed, SvgSamples samples, float radius, SvgStrokeStyle style)
    {
        var mask = 0U;
        for (var i = 1; i < points.Length; i++)
        {
            var before = i == 1 && !closed ? style.LineCap : SvgLineCap.Butt;
            var after = i == points.Length - 1 && !closed ? style.LineCap : SvgLineCap.Butt;
            mask |= Segment(points[i - 1], points[i], samples, radius, before, after);
        }

        if (closed && points.Length > 1)
        {
            mask |= Segment(points[^1], points[0], samples, radius, SvgLineCap.Butt, SvgLineCap.Butt);
        }

        return mask | Joins(points, closed, samples, radius, style);
    }

    /// <summary>Builds a join from the two unit tangents already available on a dashed outline.</summary>
    /// <param name="incoming">The unit tangent of the preceding edge.</param>
    /// <param name="point">The corner.</param>
    /// <param name="outgoing">The unit tangent of the next edge.</param>
    /// <param name="samples">The sample positions.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="style">The join and miter settings.</param>
    /// <returns>The lanes covered by the corner.</returns>
    internal static uint JoinDirections(Vector2 incoming, Vector2 point, Vector2 outgoing, SvgSamples samples, float radius, SvgStrokeStyle style) =>
        style.LineJoin == SvgLineJoin.Round ? Cap(samples, point, radius, SvgLineCap.Round) : AngularJoin(incoming, point, outgoing, samples, radius, style);

    /// <summary>Fills the outside wedges between consecutive stroke strips.</summary>
    /// <param name="points">The points that define the joins.</param>
    /// <param name="closed">Whether joins also span the closing edge.</param>
    /// <param name="samples">The sample locations in user space.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="style">The join type and miter limit.</param>
    /// <returns>The lanes covered by any join.</returns>
    private static uint Joins(ReadOnlySpan<Vector2> points, bool closed, SvgSamples samples, float radius, SvgStrokeStyle style)
    {
        if (points.Length <= 1)
        {
            return 0;
        }

        var mask = 0U;
        var start = closed ? 0 : 1;
        var end = closed ? points.Length : points.Length - 1;
        for (var i = start; i < end; i++)
        {
            var before = points[i == 0 ? points.Length - 1 : i - 1];
            var after = points[i == points.Length - 1 ? 0 : i + 1];
            mask |= Join(before, points[i], after, samples, radius, style);
        }

        return mask;
    }

    /// <summary>Builds a round, bevel or miter join on the outside of a corner.</summary>
    /// <param name="before">The preceding point.</param>
    /// <param name="point">The corner.</param>
    /// <param name="after">The following point.</param>
    /// <param name="samples">The sample positions.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="style">The join and miter settings.</param>
    /// <returns>The lanes covered by the corner.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Join(Vector2 before, Vector2 point, Vector2 after, SvgSamples samples, float radius, SvgStrokeStyle style) => style.LineJoin == SvgLineJoin.Round
        ? Cap(samples, point, radius, SvgLineCap.Round)
        : AngularJoin(Vector2.Normalize(point - before), point, Vector2.Normalize(after - point), samples, radius, style);

    /// <summary>Builds the outer bevel or miter from the unit tangents.</summary>
    /// <param name="incoming">The unit tangent of the preceding edge.</param>
    /// <param name="point">The corner.</param>
    /// <param name="outgoing">The unit tangent of the next edge.</param>
    /// <param name="samples">The sample positions.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="style">The join and miter settings.</param>
    /// <returns>The lanes covered by the corner.</returns>
    private static uint AngularJoin(Vector2 incoming, Vector2 point, Vector2 outgoing, SvgSamples samples, float radius, SvgStrokeStyle style)
    {
        var cross = (incoming.X * outgoing.Y) - (incoming.Y * outgoing.X);
        if (!float.IsFinite(cross) || cross == 0)
        {
            return 0;
        }

        var distance = MathF.CopySign(radius, cross);
        var start = new Vector2(incoming.Y, -incoming.X) * distance;
        var end = new Vector2(outgoing.Y, -outgoing.X) * distance;
        var bevel = Wedge(samples, point, point + start, point + end);
        return style.LineJoin == SvgLineJoin.Miter
            ? bevel | Miter(samples, point, start, end, new(incoming, outgoing), radius * style.MiterLimit)
            : bevel;
    }

    /// <summary>Extends the bevel to the line intersection when its ratio is within the miter limit.</summary>
    /// <param name="samples">The local pixel samples.</param>
    /// <param name="point">The corner around which the edges are joined.</param>
    /// <param name="start">The offset of the leading outside edge.</param>
    /// <param name="end">The offset of the trailing outside edge.</param>
    /// <param name="directions">The normalized incoming and outgoing directions.</param>
    /// <param name="limit">The maximum tip distance in user units.</param>
    /// <returns>The lanes covered by the extension beyond the bevel.</returns>
    private static uint Miter(SvgSamples samples, Vector2 point, Vector2 start, Vector2 end, SvgDirections directions, float limit)
    {
        var denominator = 1 + Vector2.Dot(directions.Incoming, directions.Outgoing);
        if (denominator <= 0)
        {
            return 0;
        }

        var tip = (start + end) / denominator;
        return tip.Length() <= limit ? Wedge(samples, point + start, point + tip, point + end) : 0;
    }

    /// <summary>Tests samples inside a triangular wedge irrespective of its winding.</summary>
    /// <param name="samples">The sample positions in the triangle's space.</param>
    /// <param name="firstCorner">The first corner.</param>
    /// <param name="secondCorner">The second corner.</param>
    /// <param name="thirdCorner">The third corner.</param>
    /// <returns>The lanes on or inside all three edges.</returns>
    private static uint Wedge(SvgSamples samples, Vector2 firstCorner, Vector2 secondCorner, Vector2 thirdCorner)
    {
        var firstToSecond = secondCorner - firstCorner;
        var firstToThird = thirdCorner - firstCorner;
        if (MathF.Abs((firstToSecond.X * firstToThird.Y) - (firstToSecond.Y * firstToThird.X)) <= float.Epsilon)
        {
            return 0;
        }

        var first = Side(samples, firstCorner, secondCorner);
        var second = Side(samples, secondCorner, thirdCorner);
        var third = Side(samples, thirdCorner, firstCorner);
        var positive = Vector128.GreaterThanOrEqual(first, Vector128<float>.Zero)
            & Vector128.GreaterThanOrEqual(second, Vector128<float>.Zero)
            & Vector128.GreaterThanOrEqual(third, Vector128<float>.Zero);
        var negative = Vector128.LessThanOrEqual(first, Vector128<float>.Zero)
            & Vector128.LessThanOrEqual(second, Vector128<float>.Zero)
            & Vector128.LessThanOrEqual(third, Vector128<float>.Zero);
        return (positive | negative).ExtractMostSignificantBits();
    }

    /// <summary>Computes the signed side of an edge for all pixel samples.</summary>
    /// <param name="samples">The points to classify.</param>
    /// <param name="from">The edge's start.</param>
    /// <param name="to">The edge's end.</param>
    /// <returns>The signed side values.</returns>
    private static Vector128<float> Side(SvgSamples samples, Vector2 from, Vector2 to) =>
        ((samples.Y - Vector128.Create(from.Y)) * (to.X - from.X)) - ((samples.X - Vector128.Create(from.X)) * (to.Y - from.Y));

    /// <summary>Tests the stroke strip and any projecting endpoint caps.</summary>
    /// <param name="start">The segment start.</param>
    /// <param name="end">The segment end.</param>
    /// <param name="samples">The locations to test in local coordinates.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="before">The start cap.</param>
    /// <param name="after">The end cap.</param>
    /// <returns>The lanes covered by the segment or either cap.</returns>
    private static uint Segment(Vector2 start, Vector2 end, SvgSamples samples, float radius, SvgLineCap before, SvgLineCap after)
    {
        var delta = end - start;
        var length = delta.Length();
        if (length == 0)
        {
            return PointCaps(samples, start, radius, before, after);
        }

        var direction = delta / length;
        var x = samples.X - Vector128.Create(start.X);
        var y = samples.Y - Vector128.Create(start.Y);
        var along = (x * direction.X) + (y * direction.Y);
        var across = Vector128.Abs((x * direction.Y) - (y * direction.X));
        var left = Vector128.Create(before == SvgLineCap.Square ? -radius : 0);
        var right = Vector128.Create(length + (after == SvgLineCap.Square ? radius : 0));
        var strip = Vector128.GreaterThanOrEqual(along, left) & Vector128.LessThanOrEqual(along, right)
            & Vector128.LessThanOrEqual(across, Vector128.Create(radius));
        return strip.ExtractMostSignificantBits() | Cap(samples, start, radius, before) | Cap(samples, end, radius, after);
    }

    /// <summary>Strokes a zero-length segment with a round dot or an axis-aligned square.</summary>
    /// <param name="samples">The sample positions in user coordinates.</param>
    /// <param name="point">The point to stroke.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="before">The starting cap.</param>
    /// <param name="after">The ending cap.</param>
    /// <returns>The lanes covered by the point caps.</returns>
    private static uint PointCaps(SvgSamples samples, Vector2 point, float radius, SvgLineCap before, SvgLineCap after)
    {
        if (before == SvgLineCap.Square || after == SvgLineCap.Square)
        {
            var extent = Vector128.Create(radius);
            var x = Vector128.Abs(samples.X - Vector128.Create(point.X));
            var y = Vector128.Abs(samples.Y - Vector128.Create(point.Y));
            return (Vector128.LessThanOrEqual(x, extent) & Vector128.LessThanOrEqual(y, extent)).ExtractMostSignificantBits();
        }

        return Cap(samples, point, radius, before) | Cap(samples, point, radius, after);
    }

    /// <summary>Tests the extra coverage of a round cap or circular join.</summary>
    /// <param name="samples">The local sample positions.</param>
    /// <param name="point">The centre of the round endpoint.</param>
    /// <param name="radius">The cap radius.</param>
    /// <param name="cap">The endpoint style.</param>
    /// <returns>The lanes covered by the round cap, or zero for other styles.</returns>
    private static uint Cap(SvgSamples samples, Vector2 point, float radius, SvgLineCap cap)
    {
        if (cap != SvgLineCap.Round)
        {
            return 0;
        }

        var x = samples.X - Vector128.Create(point.X);
        var y = samples.Y - Vector128.Create(point.Y);
        var within = Vector128.LessThanOrEqual((x * x) + (y * y), Vector128.Create(radius * radius));
        return within.ExtractMostSignificantBits();
    }

    /// <summary>The unit tangent vectors to the segments at a corner.</summary>
    /// <param name="Incoming">The tangent of the preceding segment.</param>
    /// <param name="Outgoing">The tangent of the following segment.</param>
    private readonly record struct SvgDirections(Vector2 Incoming, Vector2 Outgoing);
}
