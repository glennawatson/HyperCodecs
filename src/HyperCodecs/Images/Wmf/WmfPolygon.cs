// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace HyperCodecs.Images.Wmf;

/// <summary>Rasterizes connected WMF segments and polygon interiors.</summary>
internal static class WmfPolygon
{
    /// <summary>The number of points that fit in the local scratch spans.</summary>
    private const int StackPoints = 32;

    /// <summary>The offset of the pixel sample relative to its left or top edge.</summary>
    private const double PixelCenter = 0.5;

    /// <summary>Draws a polyline or a filled, closed polygon.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The mapping, clip, pen, brush and fill rule.</param>
    /// <param name="data">The unvalidated counted point array.</param>
    /// <param name="closed">Whether to close and fill the path.</param>
    internal static void Draw(scoped ref WmfCanvas canvas, in WmfContext context, scoped ReadOnlySpan<byte> data, bool closed)
    {
        var points = WmfParameters.ReadPointArray(data);
        var count = points.Length / WmfParameters.PointBytes;
        if (count <= 1 || context.Clip.IsEmpty)
        {
            return;
        }

        var pool = ArrayPool<WmfPoint>.Shared;
        var rented = count > StackPoints ? pool.Rent(count) : null;
        try
        {
            Span<WmfPoint> storage = rented is null ? stackalloc WmfPoint[StackPoints] : rented;
            var mapped = storage[..count];
            Map(ref canvas, context.Mapping, points, mapped);
            if (closed && context.Brush != 0)
            {
                Fill(ref canvas, in context, mapped);
            }

            Stroke(ref canvas, in context, mapped, closed);
        }
        finally
        {
            if (rented is not null)
            {
                pool.Return(rented);
            }
        }
    }

    /// <summary>Transforms the vertices once for both fill and stroke.</summary>
    /// <param name="canvas">The drawing work budget.</param>
    /// <param name="mapping">The current logical-to-raster mapping.</param>
    /// <param name="source">The validated point operands.</param>
    /// <param name="target">The scratch span for mapped points.</param>
    private static void Map(scoped ref WmfCanvas canvas, in WmfMapping mapping, scoped ReadOnlySpan<byte> source, scoped Span<WmfPoint> target)
    {
        canvas.Spend(target.Length);
        for (var index = 0; index < target.Length; index++)
        {
            target[index] = mapping.Map(WmfParameters.ReadPoint(source[(index * WmfParameters.PointBytes)..]));
        }
    }

    /// <summary>Draws the connected edges without changing the current drawing position.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The device clip and pen.</param>
    /// <param name="points">The mapped vertices.</param>
    /// <param name="closed">Whether to connect the final and initial vertices.</param>
    private static void Stroke(scoped ref WmfCanvas canvas, in WmfContext context, scoped ReadOnlySpan<WmfPoint> points, bool closed)
    {
        if (context.Pen == 0)
        {
            return;
        }

        var start = closed ? points[^1] : points[0];
        var first = closed ? 0 : 1;
        foreach (var end in points[first..])
        {
            canvas.Spend(1);
            WmfLine.Draw(ref canvas, context.Clip, start, end, context.Pen);
            start = end;
        }
    }

    /// <summary>Limits fill scanlines to the overlapping vertical bounds of the vertices and clip.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The clip, brush, and fill rule.</param>
    /// <param name="points">The mapped vertices.</param>
    private static void Fill(scoped ref WmfCanvas canvas, in WmfContext context, scoped ReadOnlySpan<WmfPoint> points)
    {
        var top = int.MaxValue;
        var bottom = int.MinValue;
        foreach (var point in points)
        {
            top = Math.Min(top, point.Y);
            bottom = Math.Max(bottom, point.Y);
        }

        top = Math.Max(top, context.Clip.Top);
        bottom = Math.Min(bottom, context.Clip.Bottom);
        if (top >= bottom)
        {
            return;
        }

        FillRows(ref canvas, in context, points, top, bottom);
    }

    /// <summary>Sorts each visible row's crossings by their horizontal position.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The clip, brush, and fill rule.</param>
    /// <param name="points">The mapped vertices.</param>
    /// <param name="top">The first visible row.</param>
    /// <param name="bottom">The exclusive last visible row.</param>
    private static void FillRows(scoped ref WmfCanvas canvas, in WmfContext context, scoped ReadOnlySpan<WmfPoint> points, int top, int bottom)
    {
        var crossingsPool = ArrayPool<double>.Shared;
        var directionsPool = ArrayPool<int>.Shared;
        var count = points.Length;
        var rentedCrossings = count > StackPoints ? crossingsPool.Rent(count) : null;
        var rentedDirections = count > StackPoints ? directionsPool.Rent(count) : null;
        try
        {
            Span<double> crossings = rentedCrossings is null ? stackalloc double[StackPoints] : rentedCrossings;
            Span<int> directions = rentedDirections is null ? stackalloc int[StackPoints] : rentedDirections;
            for (var y = top; y < bottom; y++)
            {
                canvas.Spend(count);
                var length = Crossings(points, y + PixelCenter, crossings, directions);
                canvas.Spend((long)length * BitOperations.Log2((uint)length + 1));
                crossings[..length].Sort(directions[..length]);
                FillCrossings(ref canvas, in context, y, crossings[..length], directions[..length]);
            }
        }
        finally
        {
            if (rentedDirections is not null)
            {
                directionsPool.Return(rentedDirections);
            }

            if (rentedCrossings is not null)
            {
                crossingsPool.Return(rentedCrossings);
            }
        }
    }

    /// <summary>Records each edge's scanline crossing and winding direction, ignoring horizontal edges.</summary>
    /// <param name="points">The mapped vertices.</param>
    /// <param name="y">The vertical sample position.</param>
    /// <param name="crossings">Storage for crossing coordinates.</param>
    /// <param name="directions">Storage for the winding changes at each crossing.</param>
    /// <returns>The number of crossings.</returns>
    private static int Crossings(ReadOnlySpan<WmfPoint> points, double y, Span<double> crossings, Span<int> directions)
    {
        var length = 0;
        var start = points[^1];
        foreach (var end in points)
        {
            if ((start.Y <= y) != (end.Y <= y))
            {
                crossings[length] = start.X + ((end.X - start.X) * ((y - start.Y) / (end.Y - start.Y)));
                directions[length] = end.Y > start.Y ? 1 : -1;
                length++;
            }

            start = end;
        }

        return length;
    }

    /// <summary>Fills runs whose parity or winding places them inside the polygon.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The clip, brush, and fill rule.</param>
    /// <param name="row">The raster row.</param>
    /// <param name="crossings">The sorted scanline crossings.</param>
    /// <param name="directions">The winding changes for the sorted crossings.</param>
    private static void FillCrossings(scoped ref WmfCanvas canvas, in WmfContext context, int row, scoped ReadOnlySpan<double> crossings, scoped ReadOnlySpan<int> directions)
    {
        var winding = 0;
        var left = 0;
        for (var index = 0; index < crossings.Length; index++)
        {
            var right = (int)Math.Ceiling(crossings[index] - PixelCenter);
            if (winding != 0)
            {
                canvas.Fill(Math.Max(left, context.Clip.Left), Math.Min(right, context.Clip.Right), row, context.Brush);
            }

            winding = context.WindingFill ? winding + directions[index] : 1 - winding;
            left = right;
        }
    }
}
