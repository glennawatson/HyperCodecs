// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Scan-converts edges one row at a time into anti-aliased coverage and hands each row's coverage to a painter. Working memory is the
/// edges, an index of the edges crossing the current row, one float area row and one byte coverage row, all from the shared pool; a
/// 4K row's area buffer is 15 KB, so it stays in the first-level cache while the row's edges are added.
/// </summary>
internal static class ShapeRaster
{
    /// <summary>The cells the area buffer has beyond the image width: a piece's last cell can be one past its right edge.</summary>
    internal const int AreaPadding = 2;

    /// <summary>The largest coverage.</summary>
    private const float FullCoverage = byte.MaxValue;

    /// <summary>Half a step, for rounding.</summary>
    private const float Half = 0.5F;

    /// <summary>The winding period of the even-odd rule.</summary>
    private const float EvenOddPeriod = 2;

    /// <summary>Fills a path into an image through a painter.</summary>
    /// <typeparam name="TPainter">The painter, which writes coverage into the image.</typeparam>
    /// <param name="pixels">The image.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="segments">The path's segments.</param>
    /// <param name="shape">The transform and fill rule.</param>
    /// <param name="painter">The painter.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Fill<TPainter>(
        Span<byte> pixels,
        ImageBufferLayout layout,
        ReadOnlySpan<ImagePathSegment> segments,
        in ShapeOptions shape,
        TPainter painter,
        CancellationToken cancellationToken)
        where TPainter : struct, IShapePainter
    {
        var (width, height) = layout.Size;
        var edges = ArrayPool<ShapeEdge>.Shared.Rent(Math.Max(1, segments.Length));
        var active = ArrayPool<int>.Shared.Rent(Math.Max(1, segments.Length));
        var area = ArrayPool<float>.Shared.Rent(width + AreaPadding);
        var coverage = ArrayPool<byte>.Shared.Rent(width);
        try
        {
            var count = ShapeEdges.Prepare(segments, shape.Transform, edges);
            area.AsSpan(0, width + AreaPadding).Clear();
            var rows = new ShapeRows(edges, count, active, area, coverage, width);
            var first = count == 0 ? height : Math.Max(0, (int)MathF.Floor(edges[0].Top));
            var state = new ShapeRowState(0, 0);
            for (var row = first; row < height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                state = Advance(rows, state, row);
                if (state.Active == 0 && state.Next >= count)
                {
                    break;
                }

                var touched = AddRow(rows, state.Active, row);
                if (touched.IsEmpty)
                {
                    continue;
                }

                var start = touched.First;
                var end = Resolve(rows, touched, shape.Rule);
                painter.Paint(FrameLayout.Row(pixels, layout, row), row, coverage.AsSpan(start, end - start), start);
            }
        }
        finally
        {
            ArrayPool<ShapeEdge>.Shared.Return(edges);
            ArrayPool<int>.Shared.Return(active);
            ArrayPool<float>.Shared.Return(area);
            ArrayPool<byte>.Shared.Return(coverage);
        }
    }

    /// <summary>Adds the edges that start above the row's bottom and drops those that ended above its top.</summary>
    /// <param name="rows">The working buffers.</param>
    /// <param name="state">The active count and next edge.</param>
    /// <param name="row">The row.</param>
    /// <returns>The new state.</returns>
    private static ShapeRowState Advance(in ShapeRows rows, ShapeRowState state, int row)
    {
        var (active, next) = state;
        var kept = 0;
        for (var index = 0; index < active; index++)
        {
            var edge = rows.Active[index];
            if (rows.Edges[edge].Bottom <= row)
            {
                continue;
            }

            rows.Active[kept] = edge;
            kept++;
        }

        while (next < rows.Count && rows.Edges[next].Top < row + 1)
        {
            rows.Active[kept] = next;
            kept++;
            next++;
        }

        return new(kept, next);
    }

    /// <summary>Adds every active edge's piece within the row.</summary>
    /// <param name="rows">The working buffers.</param>
    /// <param name="active">The active edges.</param>
    /// <param name="row">The row.</param>
    /// <returns>The cells written.</returns>
    private static ShapeTouched AddRow(in ShapeRows rows, int active, int row)
    {
        var touched = ShapeTouched.None;
        var area = rows.Area.AsSpan(0, rows.Width + AreaPadding);
        for (var index = 0; index < active; index++)
        {
            var edge = rows.Edges[rows.Active[index]];
            var top = MathF.Max(row, edge.Top);
            var bottom = MathF.Min(row + 1, edge.Bottom);
            if (bottom <= top)
            {
                continue;
            }

            var start = edge.TopX + ((top - edge.Top) * edge.Slope);
            var end = edge.TopX + ((bottom - edge.Top) * edge.Slope);
            ShapeArea.AddClipped(area, new(start, end, (bottom - top) * edge.Direction), rows.Width, ref touched);
        }

        return touched;
    }

    /// <summary>Sums the row's areas into coverage bytes and clears the cells used.</summary>
    /// <param name="rows">The working buffers.</param>
    /// <param name="touched">The cells written.</param>
    /// <param name="rule">The fill rule.</param>
    /// <returns>The column after the last one with coverage.</returns>
    private static int Resolve(in ShapeRows rows, ShapeTouched touched, ImageFillRule rule)
    {
        var area = rows.Area;
        var coverage = rows.Coverage;
        var last = Math.Min(touched.Last, rows.Width - 1);
        float sum = 0;
        for (var cell = touched.First; cell <= last; cell++)
        {
            sum += area[cell];
            coverage[cell] = ToByte(sum, rule);
        }

        area.AsSpan(touched.First, touched.Last - touched.First + 1).Clear();

        // Past the last written cell the winding no longer changes, so the rest of the row shares one coverage.
        var rest = ToByte(sum, rule);
        var after = Math.Max(last + 1, touched.First);
        if (rest == 0)
        {
            return after;
        }

        coverage.AsSpan(after, rows.Width - after).Fill(rest);
        return rows.Width;
    }

    /// <summary>Turns a winding sum into a coverage byte.</summary>
    /// <param name="sum">The winding.</param>
    /// <param name="rule">The fill rule.</param>
    /// <returns>The coverage, 0 to 255.</returns>
    private static byte ToByte(float sum, ImageFillRule rule)
    {
        var winding = MathF.Abs(sum);
        if (rule == ImageFillRule.EvenOdd)
        {
            winding %= EvenOddPeriod;
            winding = winding > 1 ? EvenOddPeriod - winding : winding;
        }

        return (byte)((MathF.Min(winding, 1) * FullCoverage) + Half);
    }
}
