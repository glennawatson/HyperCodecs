// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Turns path segments into rasteriser edges: transformed, clipped to the image in double precision, snapped to 1/1024ths of a pixel,
/// ordered top to bottom with their winding direction, and sorted by top. Clipping here, once per segment, leaves the row loop with
/// edges that always lie inside the image.
/// </summary>
internal static class ShapeEdges
{
    /// <summary>
    /// The bits of a sub-pixel step. At 1/1024 of a pixel, snapping and rounding move an edge by under a thousandth of a pixel, a
    /// quarter of one coverage step, and a cell's area for 1,024 edges still fits an <see cref="int"/>.
    /// </summary>
    internal const int StepBits = 10;

    /// <summary>The sub-pixel steps in a pixel.</summary>
    internal const int Steps = 1 << StepBits;

    /// <summary>The most edges one segment can become: the part left of the image, as a vertical edge on its left side, and the part inside.</summary>
    internal const int EdgesPerSegment = 2;

    /// <summary>Prepares every segment and sorts the edges by their top.</summary>
    /// <param name="segments">The segments.</param>
    /// <param name="transform">The transform applied to each point.</param>
    /// <param name="size">The image size the edges are clipped to.</param>
    /// <param name="edges">The edges written, <see cref="EdgesPerSegment"/> per segment at most.</param>
    /// <returns>The edges written.</returns>
    internal static int Prepare(ReadOnlySpan<ImagePathSegment> segments, Matrix3x2 transform, ImageSize size, Span<ShapeEdge> edges)
    {
        var count = 0;
        foreach (var segment in segments)
        {
            var from = Vector2.Transform(segment.From, transform);
            var to = Vector2.Transform(segment.To, transform);
            if (!float.IsFinite(from.X + from.Y + to.X + to.Y))
            {
                continue;
            }

            // A horizontal segment winds no pixel.
            if (from.Y < to.Y)
            {
                count = Clip(new(from, to, 1), size, edges, count);
            }
            else if (from.Y > to.Y)
            {
                count = Clip(new(to, from, -1), size, edges, count);
            }
        }

        edges[..count].Sort(static (left, right) => left.Top.CompareTo(right.Top));
        return count;
    }

    /// <summary>Clips a downward segment to the image's rows and columns and writes what winds pixels inside it.</summary>
    /// <param name="line">The segment, top first.</param>
    /// <param name="size">The image size.</param>
    /// <param name="edges">The edges.</param>
    /// <param name="count">The edges written so far.</param>
    /// <returns>The edges written now.</returns>
    private static int Clip(in ShapeLine line, ImageSize size, Span<ShapeEdge> edges, int count)
    {
        // Rows outside the image take no coverage, so the parts above and below it are dropped.
        var top = Math.Max(line.Top.Y, 0D);
        var bottom = Math.Min(line.Bottom.Y, size.Height);
        if (bottom <= top)
        {
            return count;
        }

        var part = new ShapePart(top, bottom, line.ColumnAt(top), line.ColumnAt(bottom), line.Direction);
        count = WriteLeftOfImage(line, part, edges, count);
        part = InsideRight(line, InsideLeft(line, part), size.Width);
        return Write(part, edges, count);
    }

    /// <summary>
    /// Writes the part of a segment left of the image as a vertical edge on the image's left side, which winds every pixel to its
    /// right just as the part itself would.
    /// </summary>
    /// <param name="line">The segment.</param>
    /// <param name="part">The part within the image's rows.</param>
    /// <param name="edges">The edges.</param>
    /// <param name="count">The edges written so far.</param>
    /// <returns>The edges written now.</returns>
    private static int WriteLeftOfImage(in ShapeLine line, in ShapePart part, Span<ShapeEdge> edges, int count)
    {
        if (part.TopX >= 0 && part.BottomX >= 0)
        {
            return count;
        }

        var crossing = part.TopX < 0 && part.BottomX < 0 ? part.Bottom : Crossing(line, part, 0);
        return part.TopX < 0
            ? Write(new(part.Top, crossing, 0, 0, part.Direction), edges, count)
            : Write(new(crossing, part.Bottom, 0, 0, part.Direction), edges, count);
    }

    /// <summary>Trims a part to the image's left side.</summary>
    /// <param name="line">The segment.</param>
    /// <param name="part">The part.</param>
    /// <returns>The part at or right of the left side, empty when none is.</returns>
    private static ShapePart InsideLeft(in ShapeLine line, in ShapePart part)
    {
        if (part.TopX >= 0 && part.BottomX >= 0)
        {
            return part;
        }

        if (part.TopX < 0 && part.BottomX < 0)
        {
            return part with { Bottom = part.Top };
        }

        var crossing = Crossing(line, part, 0);
        return part.TopX < 0 ? part with { Top = crossing, TopX = 0 } : part with { Bottom = crossing, BottomX = 0 };
    }

    /// <summary>Trims a part to the image's right side; what lies right of the image winds no pixel.</summary>
    /// <param name="line">The segment.</param>
    /// <param name="part">The part.</param>
    /// <param name="width">The image width.</param>
    /// <returns>The part at or left of the right side, empty when none is.</returns>
    private static ShapePart InsideRight(in ShapeLine line, in ShapePart part, double width)
    {
        if (part.TopX <= width && part.BottomX <= width)
        {
            return part;
        }

        if (part.TopX > width && part.BottomX > width)
        {
            return part with { Bottom = part.Top };
        }

        var crossing = Crossing(line, part, width);
        return part.TopX > width ? part with { Top = crossing, TopX = width } : part with { Bottom = crossing, BottomX = width };
    }

    /// <summary>Gets where a segment crosses a column, kept within a part's rows against rounding.</summary>
    /// <param name="line">The segment.</param>
    /// <param name="part">The part.</param>
    /// <param name="x">The column, which the part crosses.</param>
    /// <returns>The row coordinate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Crossing(in ShapeLine line, in ShapePart part, double x) => Math.Clamp(line.RowAt(x), part.Top, part.Bottom);

    /// <summary>Snaps a clipped part to the sub-pixel grid and writes it unless it has become horizontal.</summary>
    /// <param name="part">The part.</param>
    /// <param name="edges">The edges.</param>
    /// <param name="count">The edges written so far.</param>
    /// <returns>The edges written now.</returns>
    private static int Write(in ShapePart part, Span<ShapeEdge> edges, int count)
    {
        var top = Snap(part.Top);
        var bottom = Snap(part.Bottom);
        if (bottom <= top)
        {
            return count;
        }

        var topX = Snap(part.TopX);
        edges[count] = new(top, bottom, topX, Snap(part.BottomX) - topX, part.Direction);
        return count + 1;
    }

    /// <summary>Rounds a coordinate to the nearest sub-pixel step.</summary>
    /// <param name="value">The coordinate, inside the image.</param>
    /// <returns>The coordinate in steps.</returns>
    private static int Snap(double value) => (int)Math.Round(value * Steps);
}
