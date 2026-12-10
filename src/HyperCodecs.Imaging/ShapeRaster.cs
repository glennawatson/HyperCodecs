// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Scan-converts edges one row at a time into anti-aliased coverage and hands each row's coverage to a painter. Every coordinate is a
/// whole number of 1/1024ths of a pixel, so coverage is exact and depends only on where a shape lies against the pixel grid. Working
/// memory is the edges, an index of the edges crossing the current row, one row of cells (two numbers each) and one byte coverage
/// row, all from the shared pool; a 4K row's cells are 31 KB, inside a 48 KB first-level cache while the row's edges are added.
/// </summary>
internal static class ShapeRaster
{
    /// <summary>The cells the buffer has beyond the image width: an edge on the image's right side lands one past the last column.</summary>
    internal const int CellPadding = 1;

    /// <summary>The sub-pixel steps in a pixel.</summary>
    private const int Steps = ShapeEdges.Steps;

    /// <summary>The bits of a sub-pixel step.</summary>
    private const int StepBits = ShapeEdges.StepBits;

    /// <summary>Twice the steps in a pixel, the weight of a cell's cover against its area.</summary>
    private const int CoverWeight = Steps * 2;

    /// <summary>The bits of a full pixel's coverage value: twice the square of the steps in a pixel.</summary>
    private const int FullBits = (StepBits * 2) + 1;

    /// <summary>A full pixel's coverage value.</summary>
    private const int Full = 1 << FullBits;

    /// <summary>The winding period of the even-odd rule, two full pixels.</summary>
    private const int EvenOddPeriod = Full * 2;

    /// <summary>Half a coverage byte step, for rounding.</summary>
    private const int Rounding = Full >> 1;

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
        var capacity = Math.Max(1, segments.Length * ShapeEdges.EdgesPerSegment);
        var cellCount = (width + CellPadding) * ShapeArea.CellValues;
        var edges = ArrayPool<ShapeEdge>.Shared.Rent(capacity);
        var active = ArrayPool<int>.Shared.Rent(capacity);
        var cells = ArrayPool<int>.Shared.Rent(cellCount);
        var coverage = ArrayPool<byte>.Shared.Rent(width);
        try
        {
            var count = ShapeEdges.Prepare(segments, shape.Transform, layout.Size, edges);
            cells.AsSpan(0, cellCount).Clear();
            var rows = new ShapeRows(edges, count, active, cells, coverage, width);
            var first = count == 0 ? height : edges[0].Top >> StepBits;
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
            ArrayPool<int>.Shared.Return(cells);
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
        var rowTop = row << StepBits;
        var rowBottom = rowTop + Steps;
        var kept = 0;
        for (var index = 0; index < active; index++)
        {
            var edge = rows.Active[index];
            if (rows.Edges[edge].Bottom <= rowTop)
            {
                continue;
            }

            rows.Active[kept] = edge;
            kept++;
        }

        while (next < rows.Count && rows.Edges[next].Top < rowBottom)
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
        var cells = rows.Cells.AsSpan(0, (rows.Width + CellPadding) * ShapeArea.CellValues);
        var rowTop = row << StepBits;
        var rowBottom = rowTop + Steps;
        for (var index = 0; index < active; index++)
        {
            var edge = rows.Edges[rows.Active[index]];
            var top = Math.Max(rowTop, edge.Top);
            var bottom = Math.Min(rowBottom, edge.Bottom);
            if (bottom <= top)
            {
                continue;
            }

            ShapeArea.Add(cells, new(edge.ColumnAt(top), edge.ColumnAt(bottom), bottom - top, edge.Direction), ref touched);
        }

        return touched;
    }

    /// <summary>Sums the row's cells into coverage bytes and clears the cells used.</summary>
    /// <param name="rows">The working buffers.</param>
    /// <param name="touched">The cells written.</param>
    /// <param name="rule">The fill rule.</param>
    /// <returns>The column after the last one with coverage.</returns>
    private static int Resolve(in ShapeRows rows, ShapeTouched touched, ImageFillRule rule)
    {
        var cells = rows.Cells;
        var coverage = rows.Coverage;
        var last = Math.Min(touched.Last, rows.Width - 1);
        var winding = 0;
        var half = rows.Width + CellPadding;
        for (var cell = touched.First; cell <= last; cell++)
        {
            winding += cells[cell];
            coverage[cell] = ToByte((winding * CoverWeight) - cells[half + cell], rule);
        }

        cells.AsSpan(touched.First, touched.Last - touched.First + 1).Clear();
        cells.AsSpan(half + touched.First, touched.Last - touched.First + 1).Clear();

        // Past the last written cell the winding no longer changes, so the rest of the row shares one coverage.
        var rest = ToByte(winding * CoverWeight, rule);
        var after = Math.Max(last + 1, touched.First);
        if (rest == 0)
        {
            return after;
        }

        coverage.AsSpan(after, rows.Width - after).Fill(rest);
        return rows.Width;
    }

    /// <summary>Turns a winding value into a coverage byte.</summary>
    /// <param name="value">The winding, <see cref="Full"/> for one full pixel.</param>
    /// <param name="rule">The fill rule.</param>
    /// <returns>The coverage, 0 to 255.</returns>
    private static byte ToByte(int value, ImageFillRule rule)
    {
        var winding = Math.Abs(value);
        if (rule == ImageFillRule.EvenOdd)
        {
            winding &= EvenOddPeriod - 1;
            winding = winding > Full ? EvenOddPeriod - winding : winding;
        }

        return (byte)(((Math.Min(winding, Full) * byte.MaxValue) + Rounding) >> FullBits);
    }
}
