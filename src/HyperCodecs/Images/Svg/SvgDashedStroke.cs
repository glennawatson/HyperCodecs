// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>Samples a dashed outline without expanding repeated dashes into contour fragments.</summary>
/// <param name="edges">The measured outline and its per-edge phase.</param>
/// <param name="pattern">The normalized repeating dash pattern.</param>
internal readonly ref struct SvgDashedStroke(ReadOnlySpan<SvgDashEdge> edges, SvgDashPattern pattern)
{
    /// <summary>The prepared edges to test.</summary>
    private readonly ReadOnlySpan<SvgDashEdge> _edges = edges;

    /// <summary>The normalized dash pattern shared by the edges.</summary>
    private readonly SvgDashPattern _pattern = pattern;

    /// <summary>Samples only the portions of the row that can intersect a dashed edge.</summary>
    /// <param name="row">Receives the union of the stroke sample masks.</param>
    /// <param name="x">The first column of the row.</param>
    /// <param name="y">The current device-space row.</param>
    /// <param name="inverse">The device-to-outline transform.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="style">The cap and join style.</param>
    internal void SampleRow(Span<byte> row, int x, int y, Matrix3x2 inverse, float radius, SvgStrokeStyle style)
    {
        foreach (ref readonly var edge in _edges)
        {
            var bounds = edge.Bounds;
            if (y < bounds.Top || y >= bounds.Bottom || bounds.Right <= bounds.Left)
            {
                continue;
            }

            var limits = new Scanline(bounds.Left, y, inverse, radius, style);
            SampleEdge(row.Slice(bounds.Left - x, bounds.Right - bounds.Left), edge, limits);
        }
    }

    /// <summary>Computes coverage of one dash clipped to the current outline edge.</summary>
    /// <param name="interval">The full painted interval relative to the nearest point on the edge.</param>
    /// <param name="lane">The sample, edge boundaries and stroke settings.</param>
    /// <returns>Whether the interval or either of its caps covers this sample.</returns>
    private static bool Paints(SvgDashPatternInterval interval, in Lane lane)
    {
        var start = Math.Max(interval.Start, lane.EdgeStart);
        var end = Math.Min(interval.End, lane.EdgeEnd);
        if (end < start)
        {
            return false;
        }

        if ((lane.Flags & SvgDashEdgeFlags.Last) != 0 && lane.EdgeEnd > lane.EdgeStart && interval.Start >= lane.EdgeEnd)
        {
            return false;
        }

        if (lane.Along >= start && lane.Along <= end && end > start)
        {
            return true;
        }

        return lane.Cap != SvgLineCap.Butt && CapsCover(interval, lane, start, end);
    }

    /// <summary>Checks whether a real dash endpoint, not an edge division of a joined dash, reaches the sample.</summary>
    /// <param name="interval">The full painted interval.</param>
    /// <param name="lane">The sample and the extent of its outline edge.</param>
    /// <param name="start">The clipped start.</param>
    /// <param name="end">The clipped end.</param>
    /// <returns>Whether either endpoint cap covers the sample.</returns>
    private static bool CapsCover(SvgDashPatternInterval interval, in Lane lane, double start, double end)
    {
        var boundaryStart = (lane.Flags & SvgDashEdgeFlags.CapStart) != 0;
        var boundaryEnd = (lane.Flags & SvgDashEdgeFlags.CapEnd) != 0;
        var before = lane.Along <= start && (boundaryStart || (interval.Start >= lane.EdgeStart && start < lane.EdgeEnd));
        var after = lane.Along >= end && (boundaryEnd || (interval.End <= lane.EdgeEnd && end > lane.EdgeStart));
        return (before && ProjectionCovers(start - lane.Along, lane)) || (after && ProjectionCovers(lane.Along - end, lane));
    }

    /// <summary>Tests the projecting part of the cap outside a dash's center line interval.</summary>
    /// <param name="distance">The distance outwards from the endpoint.</param>
    /// <param name="lane">The perpendicular distance and cap geometry.</param>
    /// <returns>Whether the cap reaches the sample.</returns>
    private static bool ProjectionCovers(double distance, in Lane lane) => lane.Cap == SvgLineCap.Square
        ? distance <= lane.Radius
        : (distance * distance) + ((double)lane.Across * lane.Across) <= (double)lane.Radius * lane.Radius;

    /// <summary>Unions the sample mask of one edge with the other edges on this row.</summary>
    /// <param name="row">The portion of the row within the edge's bounds.</param>
    /// <param name="edge">The measured edge.</param>
    /// <param name="line">The row coordinates and stroke style.</param>
    private void SampleEdge(Span<byte> row, in SvgDashEdge edge, in Scanline line)
    {
        for (var column = 0; column < row.Length; column++)
        {
            var uncovered = SvgSamples.AllLanes & ~(uint)row[column];
            if (uncovered == 0)
            {
                continue;
            }

            var samples = SvgSamples.Pixel(line.Left + column, line.Y).Transform(line.Inverse);
            var mask = EdgeCoverage(edge, samples, line.Radius, line.Style.LineCap, uncovered);
            if (edge.Incoming != Vector2.Zero)
            {
                mask |= SvgStroke.JoinDirections(edge.Incoming, edge.Start, edge.Tangent, samples, line.Radius, line.Style);
            }

            row[column] |= (byte)mask;
        }
    }

    /// <summary>Projects candidate samples onto an edge and skips those outside all possible caps and strips.</summary>
    /// <param name="edge">The edge with its initial dash phase.</param>
    /// <param name="samples">The subpixel positions in user space.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="cap">The shape of dash endpoints.</param>
    /// <param name="candidates">The unpainted lanes that may contribute.</param>
    /// <returns>The covered sample mask.</returns>
    private uint EdgeCoverage(in SvgDashEdge edge, SvgSamples samples, float radius, SvgLineCap cap, uint candidates)
    {
        var x = samples.X - Vector128.Create(edge.Start.X);
        var y = samples.Y - Vector128.Create(edge.Start.Y);
        var along = (x * edge.Tangent.X) + (y * edge.Tangent.Y);
        var across = Vector128.Abs((x * edge.Tangent.Y) - (y * edge.Tangent.X));
        var extension = cap == SvgLineCap.Butt ? 0 : radius;
        var near = Vector128.LessThanOrEqual(across, Vector128.Create(radius)) & Vector128.GreaterThanOrEqual(along, Vector128.Create(-extension))
            & Vector128.LessThanOrEqual(along, Vector128.Create(edge.Length + extension));
        var lanes = near.ExtractMostSignificantBits() & candidates;
        var result = 0U;
        while (lanes != 0)
        {
            var index = BitOperations.TrailingZeroCount(lanes);
            var lane = 1U << index;
            if (Covers(edge, along.GetElement(index), across.GetElement(index), radius, cap))
            {
                result |= lane;
            }

            lanes ^= lane;
        }

        return result;
    }

    /// <summary>Tests the closest painted intervals to a projected lane.</summary>
    /// <param name="edge">The edge geometry and phase.</param>
    /// <param name="along">The sample's distance along the edge.</param>
    /// <param name="across">The sample's distance from the centre line.</param>
    /// <param name="radius">The stroke half-width.</param>
    /// <param name="cap">The shape of dash endpoints.</param>
    /// <returns>Whether this edge paints the sample.</returns>
    private bool Covers(in SvgDashEdge edge, float along, float across, float radius, SvgLineCap cap)
    {
        var probe = (double)Math.Clamp(along, 0, edge.Length);
        var phase = _pattern.Advance(edge.Phase, probe);
        var index = cap == SvgLineCap.Butt ? _pattern.FindAfter(phase) : _pattern.Find(phase);
        var range = new Lane(-probe, edge.Length - probe, along - probe, across, radius, cap, edge.Flags);
        if (Paints(_pattern.Relative(index, phase), range))
        {
            return true;
        }

        return cap != SvgLineCap.Butt && AdjacentCapCovers(index, phase, range);
    }

    /// <summary>Tests adjacent caps when the first dash found does not paint a projected sample.</summary>
    /// <param name="index">The first dash ending at or after the sample.</param>
    /// <param name="phase">The sample's distance through one cycle.</param>
    /// <param name="range">The sample and edge relative to the projected phase.</param>
    /// <returns>Whether a nearby dash cap paints the sample.</returns>
    private bool AdjacentCapCovers(int index, double phase, in Lane range)
    {
        // Dashes starting at the path end do not paint, even when several zero-length dashes share that phase.
        var atEnd = range.EdgeEnd == 0 && range.EdgeStart < 0 && (range.Flags & SvgDashEdgeFlags.Last) != 0;
        return atEnd
            ? Paints(_pattern.Relative(_pattern.FindBefore(phase), phase), range)
            : Paints(_pattern.Relative(index - 1, phase), range) || Paints(_pattern.Relative(index + 1, phase), range);
    }

    /// <summary>One sample expressed in coordinates relative to the closest point on the edge.</summary>
    /// <param name="EdgeStart">The start of the edge.</param>
    /// <param name="EdgeEnd">The end of the edge.</param>
    /// <param name="Along">The lane's relative projection onto the center line.</param>
    /// <param name="Across">The distance from the center line.</param>
    /// <param name="Radius">The stroke half-width.</param>
    /// <param name="Cap">The cap style.</param>
    /// <param name="Flags">Whether the edge is capped at a subpath endpoint.</param>
    private readonly record struct Lane(double EdgeStart, double EdgeEnd, double Along, float Across, float Radius, SvgLineCap Cap, SvgDashEdgeFlags Flags);

    /// <summary>The coordinate and style data shared while sampling one edge within a row.</summary>
    /// <param name="Left">The first column of the edge's bounds.</param>
    /// <param name="Y">The raster row.</param>
    /// <param name="Inverse">The device-to-outline transform.</param>
    /// <param name="Radius">The stroke half-width.</param>
    /// <param name="Style">The endpoint and join styles.</param>
    private readonly record struct Scanline(int Left, int Y, Matrix3x2 Inverse, float Radius, SvgStrokeStyle Style);
}
