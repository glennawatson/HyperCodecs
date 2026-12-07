// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Rasterizes the axis-aligned WMF shapes.</summary>
internal static class WmfShapes
{
    /// <summary>The center of an integer-addressed pixel.</summary>
    private const double PixelCenter = 0.5;

    /// <summary>Draws a filled rectangle with a one-pixel outline wholly inside its edges.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The current clipping rectangle, pen and brush.</param>
    /// <param name="bounds">The mapped rectangle.</param>
    internal static void Rectangle(scoped ref WmfCanvas canvas, in WmfContext context, WmfBounds bounds)
    {
        var visible = context.Clip.Intersect(bounds);
        if (visible.IsEmpty || (context.Pen == 0 && context.Brush == 0))
        {
            return;
        }

        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            if (context.Pen == 0 || (y != bounds.Top && y != bounds.Bottom - 1))
            {
                PaintRun(ref canvas, visible, bounds.Left, bounds.Right, y, in context);
            }
            else
            {
                canvas.Fill(visible.Left, visible.Right, y, context.Pen);
            }
        }
    }

    /// <summary>Draws an ellipse and the difference between its outer and inset ellipses.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="context">The current clipping rectangle, pen and brush.</param>
    /// <param name="bounds">The mapped enclosing rectangle.</param>
    internal static void Ellipse(scoped ref WmfCanvas canvas, in WmfContext context, WmfBounds bounds)
    {
        var visible = context.Clip.Intersect(bounds);
        if (visible.IsEmpty || (context.Pen == 0 && context.Brush == 0))
        {
            return;
        }

        var centerX = (bounds.Left + (double)bounds.Right) * PixelCenter;
        var centerY = (bounds.Top + (double)bounds.Bottom) * PixelCenter;
        var radiusX = bounds.Width * PixelCenter;
        var radiusY = bounds.Height * PixelCenter;
        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            canvas.Spend(1);
            var offset = y + PixelCenter - centerY;
            var outer = EllipseRun(centerX, radiusX, radiusY, offset);
            var inner = EllipseRun(centerX, radiusX - 1, radiusY - 1, offset);
            PaintEllipseRun(ref canvas, visible, outer, inner, y, in context);
        }
    }

    /// <summary>Finds the half-open columns whose pixel centers lie within an ellipse at this row.</summary>
    /// <param name="center">The horizontal ellipse center.</param>
    /// <param name="radiusX">The horizontal radius.</param>
    /// <param name="radiusY">The vertical radius.</param>
    /// <param name="offset">The signed vertical distance from the ellipse center.</param>
    /// <returns>The inclusive left and exclusive right columns.</returns>
    private static WmfPoint EllipseRun(double center, double radiusX, double radiusY, double offset)
    {
        if (radiusX <= 0 || radiusY <= 0 || Math.Abs(offset) >= radiusY)
        {
            return default;
        }

        var normalized = offset / radiusY;
        var half = radiusX * Math.Sqrt(1 - (normalized * normalized));
        return new((int)Math.Ceiling(center - half - PixelCenter), (int)Math.Floor(center + half - PixelCenter) + 1);
    }

    /// <summary>Paints the portion of an outer ellipse outside its inset ellipse as the outline.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="clip">The visible bounds.</param>
    /// <param name="outer">The outer span of the ellipse on this row.</param>
    /// <param name="inner">The inset span of the ellipse on this row.</param>
    /// <param name="row">The raster row.</param>
    /// <param name="context">The pen and brush.</param>
    private static void PaintEllipseRun(scoped ref WmfCanvas canvas, WmfBounds clip, WmfPoint outer, WmfPoint inner, int row, in WmfContext context)
    {
        if (context.Pen == 0)
        {
            FillClipped(ref canvas, clip, outer.X, outer.Y, row, context.Brush);
        }
        else if (inner.X >= inner.Y)
        {
            FillClipped(ref canvas, clip, outer.X, outer.Y, row, context.Pen);
        }
        else
        {
            FillClipped(ref canvas, clip, outer.X, inner.X, row, context.Pen);
            FillClipped(ref canvas, clip, inner.X, inner.Y, row, context.Brush);
            FillClipped(ref canvas, clip, inner.Y, outer.Y, row, context.Pen);
        }
    }

    /// <summary>Paints an interior rectangle row with optional one-pixel pen edges.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="clip">The visible bounds.</param>
    /// <param name="left">The logical left edge after mapping.</param>
    /// <param name="right">The logical right edge after mapping.</param>
    /// <param name="row">The raster row.</param>
    /// <param name="context">The pen and brush.</param>
    private static void PaintRun(scoped ref WmfCanvas canvas, WmfBounds clip, int left, int right, int row, in WmfContext context)
    {
        canvas.Spend(1);
        if (context.Pen == 0)
        {
            FillClipped(ref canvas, clip, left, right, row, context.Brush);
            return;
        }

        FillClipped(ref canvas, clip, left, left + 1, row, context.Pen);
        FillClipped(ref canvas, clip, left + 1, right - 1, row, context.Brush);
        FillClipped(ref canvas, clip, right - 1, right, row, context.Pen);
    }

    /// <summary>Fills only the visible part of a horizontal run with an opaque color.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="clip">The visible bounds.</param>
    /// <param name="left">The inclusive start column.</param>
    /// <param name="right">The exclusive end column.</param>
    /// <param name="row">The raster row.</param>
    /// <param name="color">The pen or brush color.</param>
    private static void FillClipped(scoped ref WmfCanvas canvas, WmfBounds clip, int left, int right, int row, uint color)
    {
        if (color == 0)
        {
            return;
        }

        canvas.Fill(Math.Max(left, clip.Left), Math.Min(right, clip.Right), row, color);
    }
}
