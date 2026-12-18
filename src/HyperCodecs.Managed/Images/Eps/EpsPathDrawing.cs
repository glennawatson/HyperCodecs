// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Images.Eps;

/// <summary>Sends PostScript contours directly to the shared scan converter.</summary>
internal static class EpsPathDrawing
{
    /// <summary>The largest user coordinate retained at single-precision pixel accuracy.</summary>
    private const float MaximumCoordinate = 16_777_216;

    /// <summary>Starts a new subpath and sets its current point.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="point">The first point.</param>
    internal static void Move(scoped ref EpsDrawingState state, Vector2 point)
    {
        ValidatePoint(ref state, point);
        (state.Path ??= new()).Move(point);
    }

    /// <summary>Appends a line to an existing subpath.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="point">The line's endpoint.</param>
    internal static void Line(scoped ref EpsDrawingState state, Vector2 point)
    {
        var path = RequirePath(ref state);
        ValidatePoint(ref state, point);
        path.Line(point);
    }

    /// <summary>Appends a cubic curve to an existing subpath.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="first">The first control point.</param>
    /// <param name="second">The second control point.</param>
    /// <param name="end">The curve endpoint.</param>
    internal static void Curve(scoped ref EpsDrawingState state, Vector2 first, Vector2 second, Vector2 end)
    {
        var path = RequirePath(ref state);
        ValidatePoint(ref state, first);
        ValidatePoint(ref state, second);
        ValidatePoint(ref state, end);
        SvgCurves.Cubic(path.StartSegment(), path.Current, first, second, end);
        path.SetCurveEnd(end, second);
    }

    /// <summary>Gets the active point for a relative path operator.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <returns>The last endpoint in user space.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector2 CurrentPoint(scoped ref EpsDrawingState state) => RequirePath(ref state).Current;

    /// <summary>Paints and then discards the current path.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="stroke">Whether to stroke instead of filling.</param>
    /// <param name="evenOdd">Whether to fill with the even-odd rule.</param>
    internal static void PaintPath(scoped ref EpsDrawingState state, bool stroke, bool evenOdd)
    {
        if (state.Path is not { } path)
        {
            return;
        }

        path.Finish(false);
        Paint(ref state, path.Contours, stroke, evenOdd);
        state.Path = null;
    }

    /// <summary>Paints a rectangle without modifying the active path.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="origin">The rectangle origin.</param>
    /// <param name="extent">The signed width and height.</param>
    /// <param name="stroke">Whether to stroke instead of filling.</param>
    internal static void Rectangle(scoped ref EpsDrawingState state, Vector2 origin, Vector2 extent, bool stroke)
    {
        var end = origin + extent;
        ValidatePoint(ref state, origin);
        ValidatePoint(ref state, end);
        if (stroke || (extent.X != 0 && extent.Y != 0))
        {
            Paint(ref state, [new([origin, new(end.X, origin.Y), end, new(origin.X, end.Y)], true)], stroke, evenOdd: false);
        }
    }

    /// <summary>Composites one drawing using the current transform and solid pen.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="contours">The path geometry being painted.</param>
    /// <param name="stroke">Whether to stroke instead of filling.</param>
    /// <param name="evenOdd">Whether to use even-odd filling.</param>
    /// <exception cref="NotSupportedException">The stroke width is outside the supported range.</exception>
    private static void Paint(scoped ref EpsDrawingState state, List<SvgContour> contours, bool stroke, bool evenOdd)
    {
        const int RedShift = 16;
        const int GreenShift = 8;
        var pen = state.Pen;
        if (stroke && (pen.Width == 0 || pen.Width > MaximumCoordinate))
        {
            throw new NotSupportedException("The stroke width is outside the supported range.");
        }

        var color = new SvgColor((byte)(pen.Color >> RedShift), (byte)(pen.Color >> GreenShift), (byte)pen.Color, byte.MaxValue);
        var paint = new SvgPaint(color, false, default);
        var style = SvgStyle.Initial with
        {
            Fill = stroke ? default : paint,
            Stroke = stroke ? paint : default,
            EvenOdd = evenOdd,
            StrokeWidth = pen.Width,
            LineCap = pen.LineCap,
            LineJoin = pen.LineJoin,
            MiterLimit = pen.MiterLimit,
        };
        var raster = state.RasterState;
        raster.Visit();
        state.RasterState = raster;
        SvgRaster.Draw(new(contours, null), new(pen.Transform * state.Viewport, default, style, null), state.Surface, ref raster);
    }

    /// <summary>Gets an active path that can be extended.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <returns>The path containing the current point.</returns>
    /// <exception cref="InvalidDataException">The active path does not have a current point.</exception>
    private static SvgPathState RequirePath(scoped ref EpsDrawingState state) =>
        state.Path ?? throw new InvalidDataException("The PostScript path operator requires a current point.");

    /// <summary>Checks that the managed drawing backend can represent a point.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="point">The user-space point.</param>
    /// <exception cref="NotSupportedException">The point is outside the managed drawing coordinate range.</exception>
    private static void ValidatePoint(scoped ref EpsDrawingState state, Vector2 point)
    {
        if (!InRange(point) || !InRange(Vector2.Transform(point, state.Pen.Transform * state.Viewport)))
        {
            throw new NotSupportedException("A PostScript path is outside the managed drawing coordinate range.");
        }
    }

    /// <summary>Checks both finite coordinates against the rasterizer's range.</summary>
    /// <param name="point">The point to check.</param>
    /// <returns>Whether neither coordinate exceeds the supported magnitude.</returns>
    private static bool InRange(Vector2 point) =>
        MathF.Abs(point.X) <= MaximumCoordinate && MathF.Abs(point.Y) <= MaximumCoordinate;
}
