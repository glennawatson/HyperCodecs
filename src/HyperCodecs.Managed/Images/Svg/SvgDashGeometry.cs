// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Prepares lengths and dash phases for the flattened subpaths of an SVG graphic.</summary>
internal static class SvgDashGeometry
{
    /// <summary>The edges of a sharp rectangle.</summary>
    private const int RectangleEdges = 4;

    /// <summary>Returns a capacity sufficient for the distinct outline edges.</summary>
    /// <param name="shape">The shape to stroke.</param>
    /// <returns>The maximum number of edges in the prepared outline.</returns>
    internal static int Capacity(in SvgShape shape)
    {
        if (shape.Rectangle.HasValue)
        {
            return RectangleEdges;
        }

        var count = 0;
        if (shape.Contours is { } contours)
        {
            foreach (var contour in contours)
            {
                count += contour.Points.Count;
            }
        }

        return count;
    }

    /// <summary>Records the nonempty edges and their tangents once, before the sample loop.</summary>
    /// <param name="shape">The untransformed outline.</param>
    /// <param name="edges">Scratch with at least the calculated capacity.</param>
    /// <param name="cancellationToken">Cancels the outline scan.</param>
    /// <returns>The used edge count and the measured path length.</returns>
    internal static SvgDashGeometryMeasuredOutline Measure(in SvgShape shape, Span<SvgDashEdge> edges, CancellationToken cancellationToken)
    {
        if (shape.Rectangle is { } rectangle)
        {
            Span<Vector2> corners = stackalloc Vector2[RectangleEdges];
            SvgGeometry.Corners(rectangle, corners);
            return MeasureContour(corners, true, edges, cancellationToken);
        }

        var count = 0;
        var length = 0D;
        if (shape.Contours is { } contours)
        {
            foreach (var contour in contours)
            {
                var measured = MeasureContour(CollectionsMarshal.AsSpan(contour.Points), contour.Closed, edges[count..], cancellationToken);
                count += measured.Count;
                length += measured.Length;
            }
        }

        return new(count, length);
    }

    /// <summary>Assigns each edge its initial phase and any painted joins.</summary>
    /// <param name="edges">The measured edges of all subpaths.</param>
    /// <param name="pattern">The repeating dash geometry.</param>
    /// <param name="cancellationToken">Cancels a scan of a large outline.</param>
    internal static void ApplyPattern(Span<SvgDashEdge> edges, scoped in SvgDashPattern pattern, CancellationToken cancellationToken)
    {
        var initial = pattern.InitialPhase;
        var phase = initial;
        var start = 0;
        for (var index = 0; index < edges.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var edge = edges[index];
            var flags = edge.Flags;
            if ((flags & SvgDashEdgeFlags.First) != 0)
            {
                start = index;
                phase = initial;
            }

            var incoming = HasInteriorJoin(phase, pattern) ? edge.Incoming : default;
            edges[index] = edge with { Phase = phase, Incoming = incoming };
            phase = pattern.Advance(phase, edge.Length);
            if ((flags & SvgDashEdgeFlags.Last) != 0)
            {
                SetBoundary(edges, start, index, phase, pattern);
            }
        }
    }

    /// <summary>Measures a polyline, folding zero-length edges into their nearest nonzero neighbors.</summary>
    /// <param name="points">The subpath's vertices.</param>
    /// <param name="closed">Whether to add a closing edge.</param>
    /// <param name="edges">Scratch for the measured edges.</param>
    /// <param name="cancellationToken">Cancels the outline scan.</param>
    /// <returns>The written edge count and their sum of lengths.</returns>
    private static SvgDashGeometryMeasuredOutline MeasureContour(ReadOnlySpan<Vector2> points, bool closed, Span<SvgDashEdge> edges, CancellationToken cancellationToken)
    {
        const int ClosedMinimum = 1;
        const int OpenMinimum = 2;
        if (points.Length < (closed ? ClosedMinimum : OpenMinimum))
        {
            return default;
        }

        var count = 0;
        var length = 0D;
        var last = closed ? points.Length : points.Length - 1;
        var incoming = Vector2.Zero;
        for (var index = 0; index < last; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var from = points[index];
            var delta = points[(index + 1) % points.Length] - from;
            var distance = delta.Length();
            if (distance <= 0 || !float.IsFinite(distance))
            {
                continue;
            }

            var direction = delta / distance;
            edges[count] = new(from, direction, distance, 0, incoming, SvgDashEdgeFlags.None);
            count++;
            incoming = direction;
            length += distance;
        }

        if (count == 0)
        {
            edges[0] = new(points[0], Vector2.UnitX, 0, 0, default, SvgDashEdgeFlags.None);
            count = 1;
        }

        edges[0] = edges[0] with { Flags = SvgDashEdgeFlags.First };
        var lastEdge = edges[count - 1];
        edges[count - 1] = lastEdge with { Flags = lastEdge.Flags | SvgDashEdgeFlags.Last | (closed ? SvgDashEdgeFlags.Closed : SvgDashEdgeFlags.None) };
        return new(count, length);
    }

    /// <summary>Checks whether the same dash crosses an interior vertex.</summary>
    /// <param name="phase">The phase exactly at the vertex.</param>
    /// <param name="pattern">The repeating dash pattern.</param>
    /// <returns>True when the vertex lies strictly inside a painted dash.</returns>
    private static bool HasInteriorJoin(double phase, scoped in SvgDashPattern pattern) =>
        pattern.Relative(pattern.Find(phase), phase) is { Start: < 0, End: > 0 };

    /// <summary>Joins the start and end of a closed painted loop or marks the exposed ends for caps.</summary>
    /// <param name="edges">The measured outline.</param>
    /// <param name="start">The first edge of the subpath.</param>
    /// <param name="end">The last edge of the subpath.</param>
    /// <param name="endPhase">The phase at the end of the last edge.</param>
    /// <param name="pattern">The repeating dash pattern.</param>
    private static void SetBoundary(Span<SvgDashEdge> edges, int start, int end, double endPhase, scoped in SvgDashPattern pattern)
    {
        var first = edges[start];
        var last = edges[end];
        if ((last.Flags & SvgDashEdgeFlags.Closed) != 0 && last.Length > 0 && pattern.ContinuesAtSeam(first.Phase, endPhase))
        {
            edges[start] = first with { Incoming = last.Tangent };
            return;
        }

        edges[start] = first with { Flags = first.Flags | SvgDashEdgeFlags.CapStart };
        edges[end] = edges[end] with { Flags = edges[end].Flags | SvgDashEdgeFlags.CapEnd };
    }
}
