// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>Rasterizes filled and stroked SVG contours into straight-alpha RGBA.</summary>
internal static class SvgRaster
{
    /// <summary>The radius of a unit-width stroke.</summary>
    private const float Half = 0.5F;

    /// <summary>A conservative multiplier for square stroke caps.</summary>
    private const float SquareCapExtent = 2;

    /// <summary>The byte offset of the blue channel.</summary>
    private const int BlueChannel = 2;

    /// <summary>The byte offset of the alpha channel.</summary>
    private const int AlphaChannel = 3;

    /// <summary>The number of corners of a rectangle.</summary>
    private const int RectangleCorners = 4;

    /// <summary>The stack budget for prepared edges and pattern intervals of simple dashed shapes.</summary>
    private const int InlineDashEntries = 16;

    /// <summary>The number of column masks kept on the stack for small pictures.</summary>
    private const int InlineRowMasks = 512;

    /// <summary>Draws fill and stroke inside the current viewport clips.</summary>
    /// <param name="shape">The graphic's local geometry.</param>
    /// <param name="frame">The resolved transform, clips and style.</param>
    /// <param name="surface">The destination pixels and cancellation token.</param>
    /// <param name="context">The document state used to resolve paint servers.</param>
    internal static void Draw(in SvgShape shape, in SvgFrame frame, SvgSurface surface, ref SvgSceneContext context)
    {
        var style = frame.Style;
        if ((shape.Rectangle is null && shape.Contours is not { Count: > 0 }) || !Matrix3x2.Invert(frame.Transform, out var inverse))
        {
            return;
        }

        var fill = ResolvePaint(style.Fill, shape, frame, ref context, surface.CancellationToken);
        var stroke = style.StrokeWidth > 0 ? ResolvePaint(style.Stroke, shape, frame, ref context, surface.CancellationToken) : default;
        var strokeRadius = stroke.Empty ? 0 : style.StrokeWidth * Half;
        if (fill.Empty && strokeRadius == 0)
        {
            return;
        }

        var strokeExtent = strokeRadius * (style.LineJoin == SvgLineJoin.Miter ? MathF.Max(style.MiterLimit, SquareCapExtent) : SquareCapExtent);
        var box = Bounds(shape, frame.Transform, strokeExtent, surface.Size, surface.CancellationToken);
        var paint = new SvgRasterPaint(fill, stroke, strokeRadius, style.FillOpacity, style.StrokeOpacity, style.EvenOdd, new(style.LineCap, style.LineJoin, style.MiterLimit));
        var render = new SvgRasterFrame(inverse, frame.Clip, paint, shape, null);
        if (FillOpaqueRectangle(surface, box, render))
        {
            return;
        }

        DrawOutline(surface, box, render, frame, strokeExtent);
    }

    /// <summary>Composites a finished opacity layer over the surface.</summary>
    /// <param name="surface">The backdrop receiving the layer.</param>
    /// <param name="layer">A straight-alpha raster matching the backdrop.</param>
    /// <param name="opacity">The layer opacity between zero and one.</param>
    internal static void CompositeLayer(SvgSurface surface, ReadOnlySpan<byte> layer, float opacity)
    {
        var stride = surface.Size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < layer.Length; offset += stride)
        {
            surface.CancellationToken.ThrowIfCancellationRequested();
            CompositeRow(surface.Pixels.Slice(offset, stride), layer.Slice(offset, stride), opacity);
        }
    }

    /// <summary>Applies coverage-weighted straight-alpha source-over composition.</summary>
    /// <param name="target">The backdrop pixel.</param>
    /// <param name="source">The overlaid colour.</param>
    /// <param name="opacity">The paint opacity.</param>
    /// <param name="mask">The samples covered by the source.</param>
    internal static void Over(Span<byte> target, SvgColor source, float opacity, uint mask)
    {
        if (mask == 0 || opacity == 0)
        {
            return;
        }

        if (mask == SvgSamples.AllLanes && opacity >= 1 && source.Alpha == byte.MaxValue)
        {
            target[0] = source.Red;
            target[1] = source.Green;
            target[BlueChannel] = source.Blue;
            target[AlphaChannel] = byte.MaxValue;
            return;
        }

        var alpha = source.Alpha * opacity * (BitOperations.PopCount(mask) / (float)Vector128<float>.Count);
        var backdrop = target[AlphaChannel] * (1 - (alpha / byte.MaxValue));
        var sum = alpha + backdrop;
        var resultAlpha = SvgColor.ToByte(sum);
        if (resultAlpha == 0)
        {
            return;
        }

        target[0] = SvgColor.ToByte(((source.Red * alpha) + (target[0] * backdrop)) / sum);
        target[1] = SvgColor.ToByte(((source.Green * alpha) + (target[1] * backdrop)) / sum);
        target[BlueChannel] = SvgColor.ToByte(((source.Blue * alpha) + (target[BlueChannel] * backdrop)) / sum);
        target[AlphaChannel] = resultAlpha;
    }

    /// <summary>Computes the destination extent, intersected with the output bitmap.</summary>
    /// <param name="shape">The local shape.</param>
    /// <param name="transform">The affine map from geometry to pixels.</param>
    /// <param name="strokeExtent">A conservative maximum stroke extension in user units.</param>
    /// <param name="size">The output bounds in pixels.</param>
    /// <param name="cancellationToken">Cancels the outline scan.</param>
    /// <returns>The conservative device-space extent.</returns>
    internal static SvgRasterSvgBounds Bounds(in SvgShape shape, Matrix3x2 transform, float strokeExtent, ImageSize size, CancellationToken cancellationToken)
    {
        var minimum = new Vector2(float.PositiveInfinity);
        var maximum = new Vector2(float.NegativeInfinity);
        if (shape.Rectangle is { } rectangle)
        {
            Span<Vector2> points = stackalloc Vector2[RectangleCorners];
            SvgGeometry.Corners(rectangle, points);
            Extend(points, transform, ref minimum, ref maximum);
        }
        else if (shape.Contours is { } contours)
        {
            foreach (var contour in contours)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Extend(CollectionsMarshal.AsSpan(contour.Points), transform, ref minimum, ref maximum);
            }
        }

        var margin = StrokeMargin(transform, strokeExtent);
        return PixelBounds(minimum - margin, maximum + margin, size);
    }

    /// <summary>Rounds device-space bounds to covered columns and rows.</summary>
    /// <param name="minimum">The minimum pixel coordinate.</param>
    /// <param name="maximum">The maximum pixel coordinate.</param>
    /// <param name="size">The size of the destination.</param>
    /// <returns>The device-space extent, clipped to the destination.</returns>
    private static SvgRasterSvgBounds PixelBounds(Vector2 minimum, Vector2 maximum, ImageSize size) =>
        new(Limit(MathF.Floor(minimum.X), size.Width), Limit(MathF.Floor(minimum.Y), size.Height), Limit(MathF.Ceiling(maximum.X), size.Width), Limit(MathF.Ceiling(maximum.Y), size.Height));

    /// <summary>Projects a conservative user-space stroke radius onto both device axes.</summary>
    /// <param name="transform">The local-to-device map.</param>
    /// <param name="extent">The maximum extent including caps and joins.</param>
    /// <returns>The bounding margins in device pixels.</returns>
    private static Vector2 StrokeMargin(Matrix3x2 transform, float extent) =>
        new Vector2(new Vector2(transform.M11, transform.M21).Length(), new Vector2(transform.M12, transform.M22).Length()) * extent;

    /// <summary>Attempts a row fill when paint, transform and clipping permit it.</summary>
    /// <param name="surface">The destination raster.</param>
    /// <param name="box">The device extent to fill.</param>
    /// <param name="render">The prepared shape and paint.</param>
    /// <returns>True if the entire extent was filled.</returns>
    private static bool FillOpaqueRectangle(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame render) =>
        render is
        {
            Clip: null,
            Shape.Rectangle: { } rectangle,
            Inverse: { M12: 0, M21: 0 },
            Paint: { StrokeRadius: 0, FillOpacity: >= 1, Fill: { Gradient: null, Color: { Alpha: byte.MaxValue } color } },
        } && SvgOpaqueRectangle.TryFill(surface, box, rectangle, color, render.Inverse);

    /// <summary>Dispatches to dash preparation only when the shape has a visible patterned stroke.</summary>
    /// <param name="surface">The destination pixels.</param>
    /// <param name="box">The device-space extent.</param>
    /// <param name="frame">The shape, paints and clip.</param>
    /// <param name="scene">The transform, viewport and dash presentation values.</param>
    /// <param name="strokeExtent">The maximum extent including caps and joins.</param>
    private static void DrawOutline(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame frame, in SvgFrame scene, float strokeExtent)
    {
        if (frame.Paint.StrokeRadius > 0 && scene.Style.DashArray.Count > 0)
        {
            var parameters = new DashDrawing(scene.Style.DashArray, scene.Style.DashOffset, SvgGeometry.Diagonal(scene.Viewport), scene.Transform, StrokeMargin(scene.Transform, strokeExtent));
            DrawDashed(surface, box, frame, parameters);
            return;
        }

        DrawPixels(surface, box, frame);
    }

    /// <summary>Draws the sample coverage inside the transformed extent.</summary>
    /// <param name="surface">The destination raster.</param>
    /// <param name="box">The pixel range to visit.</param>
    /// <param name="render">The shape, paints and clip.</param>
    private static void DrawPixels(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame render)
    {
        Span<Vector2> corners = stackalloc Vector2[RectangleCorners];
        var frame = render;
        if (render.Paint.StrokeRadius > 0 && render.Shape.Rectangle is { } rectangle)
        {
            SvgGeometry.Corners(rectangle, corners);
            frame = render with { Interior = SvgRectangleStroke.Interior(rectangle, render.Paint.StrokeRadius) };
        }

        for (var y = box.Top; y < box.Bottom; y++)
        {
            surface.CancellationToken.ThrowIfCancellationRequested();
            for (var x = box.Left; x < box.Right; x++)
            {
                var offset = ((y * surface.Size.Width) + x) * ImageSize.PixelBytes;
                var center = new Vector2(x + Half, y + Half);
                BlendPixel(surface.Pixels.Slice(offset, ImageSize.PixelBytes), corners, SvgSamples.Pixel(x, y), center, frame);
            }
        }
    }

    /// <summary>Prepares dash lengths and edge phases before sampling a dashed stroke.</summary>
    /// <param name="surface">The destination pixels.</param>
    /// <param name="box">The device-space extent.</param>
    /// <param name="frame">The resolved coordinate and paint state.</param>
    /// <param name="drawing">The presentation lengths and the local-to-device transform.</param>
    private static void DrawDashed(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame frame, in DashDrawing drawing)
    {
        if (box.Right <= box.Left || box.Bottom <= box.Top)
        {
            return;
        }

        var intervalCount = drawing.Array.IntervalCount;
        var edgesCount = SvgDashGeometry.Capacity(frame.Shape);
        SvgDashEdge[]? rentedEdges = null;
        SvgDashPatternInterval[]? rentedIntervals = null;
        try
        {
            Span<SvgDashEdge> edges = stackalloc SvgDashEdge[InlineDashEntries];
            Span<SvgDashPatternInterval> intervals = stackalloc SvgDashPatternInterval[InlineDashEntries];
            if (edgesCount > edges.Length)
            {
                rentedEdges = ArrayPool<SvgDashEdge>.Shared.Rent(edgesCount);
                edges = rentedEdges;
            }

            if (intervalCount > intervals.Length)
            {
                rentedIntervals = ArrayPool<SvgDashPatternInterval>.Shared.Rent(intervalCount);
                intervals = rentedIntervals;
            }

            DrawPreparedDashes(surface, box, frame, drawing, edges[..edgesCount], intervals[..intervalCount]);
        }
        finally
        {
            if (rentedIntervals is not null)
            {
                ArrayPool<SvgDashPatternInterval>.Shared.Return(rentedIntervals);
            }

            if (rentedEdges is not null)
            {
                ArrayPool<SvgDashEdge>.Shared.Return(rentedEdges);
            }
        }
    }

    /// <summary>Resolves the stroke geometry into the caller's scratch and rasterizes it.</summary>
    /// <param name="surface">The destination pixels.</param>
    /// <param name="box">The clipping extent in pixels.</param>
    /// <param name="frame">The resolved coordinate and paint state.</param>
    /// <param name="drawing">The presentation lengths and transform.</param>
    /// <param name="edges">Scratch for measured outline edges.</param>
    /// <param name="intervals">Scratch for one cycle of the pattern.</param>
    private static void DrawPreparedDashes(
        SvgSurface surface,
        SvgRasterSvgBounds box,
        in SvgRasterFrame frame,
        in DashDrawing drawing,
        scoped Span<SvgDashEdge> edges,
        scoped Span<SvgDashPatternInterval> intervals)
    {
        var measured = SvgDashGeometry.Measure(frame.Shape, edges, surface.CancellationToken);
        edges = edges[..measured.Count];
        var scale = frame.Shape.PathLength > 0 && measured.Length > 0 ? measured.Length / frame.Shape.PathLength : 1;
        var pattern = SvgDashPattern.Create(drawing.Array, drawing.Offset, intervals, drawing.Diagonal, scale, surface.CancellationToken);
        if (pattern.IsSolid)
        {
            DrawPixels(surface, box, frame);
            return;
        }

        if (frame.Shape.PathLength == 0)
        {
            var first = pattern.AtInfiniteScale();
            if (first != SvgDashPattern.InitialDash.Point)
            {
                DrawInfiniteDashes(surface, box, frame, first);
                return;
            }

            // Only the origin can have a cap. Place the next repetition beyond every edge and its caps.
            var separation = measured.Length + frame.Paint.StrokeRadius + frame.Paint.StrokeRadius + 1;
            intervals[0] = default;
            pattern = new(intervals[..1], separation, 0);
        }

        SvgDashGeometry.ApplyPattern(edges, pattern, surface.CancellationToken);
        SetEdgeBounds(edges, box, surface.Size, drawing, surface.CancellationToken);
        DrawDashedRows(surface, box, frame, new(edges, pattern));
    }

    /// <summary>Renders the fill and optionally a solid stroke when length calibration makes one run infinite.</summary>
    /// <param name="surface">The destination pixels.</param>
    /// <param name="box">The shape's extent in device pixels.</param>
    /// <param name="frame">The resolved paints and shape.</param>
    /// <param name="first">Whether the start of the subpath lies inside a dash or gap.</param>
    private static void DrawInfiniteDashes(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame frame, SvgDashPattern.InitialDash first)
    {
        if (first == SvgDashPattern.InitialDash.Solid)
        {
            DrawPixels(surface, box, frame);
            return;
        }

        if (frame.Paint.Fill.Empty)
        {
            return;
        }

        var fillOnly = frame with { Paint = frame.Paint with { StrokeRadius = 0 } };
        if (!FillOpaqueRectangle(surface, box, fillOnly))
        {
            DrawPixels(surface, box, fillOnly);
        }
    }

    /// <summary>Culls each edge to its own device rectangle before sampling pixels.</summary>
    /// <param name="edges">The prepared path edges.</param>
    /// <param name="box">The outer device bounds of the shape.</param>
    /// <param name="size">The destination dimensions.</param>
    /// <param name="drawing">The transform and stroke margins.</param>
    /// <param name="cancellationToken">Cancels preparing a large outline.</param>
    private static void SetEdgeBounds(Span<SvgDashEdge> edges, SvgRasterSvgBounds box, ImageSize size, in DashDrawing drawing, CancellationToken cancellationToken)
    {
        foreach (ref var edge in edges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = Vector2.Transform(edge.Start, drawing.Transform);
            var end = Vector2.Transform(edge.Start + (edge.Tangent * edge.Length), drawing.Transform);
            var bounds = PixelBounds(Vector2.Min(start, end) - drawing.Margin, Vector2.Max(start, end) + drawing.Margin, size);
            edge = edge with { Bounds = new(Math.Max(bounds.Left, box.Left), Math.Max(bounds.Top, box.Top), Math.Min(bounds.Right, box.Right), Math.Min(bounds.Bottom, box.Bottom)) };
        }
    }

    /// <summary>Accumulates dashed coverage by edge, then composites each covered pixel only once.</summary>
    /// <param name="surface">The destination pixels.</param>
    /// <param name="box">The stroke and fill extent in device pixels.</param>
    /// <param name="frame">The prepared paint and clip.</param>
    /// <param name="dashes">The repeating stroke and bounded edges.</param>
    private static void DrawDashedRows(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame frame, scoped in SvgDashedStroke dashes)
    {
        var width = box.Right - box.Left;
        if (width <= InlineRowMasks)
        {
            Span<byte> masks = stackalloc byte[InlineRowMasks];
            CompositeDashedRows(surface, box, frame, dashes, masks[..width]);
            return;
        }

        var rented = ArrayPool<byte>.Shared.Rent(width);
        try
        {
            CompositeDashedRows(surface, box, frame, dashes, rented.AsSpan(0, width));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Paints the dashed outline and fill one row at a time using caller-owned mask scratch.</summary>
    /// <param name="surface">The destination pixels.</param>
    /// <param name="box">The shape's extent in device pixels.</param>
    /// <param name="frame">The prepared paint and clip.</param>
    /// <param name="dashes">The repeating stroke and bounded edges.</param>
    /// <param name="masks">The reusable row masks.</param>
    private static void CompositeDashedRows(SvgSurface surface, SvgRasterSvgBounds box, in SvgRasterFrame frame, scoped in SvgDashedStroke dashes, scoped Span<byte> masks)
    {
        for (var y = box.Top; y < box.Bottom; y++)
        {
            surface.CancellationToken.ThrowIfCancellationRequested();
            masks.Clear();
            dashes.SampleRow(masks, box.Left, y, frame.Inverse, frame.Paint.StrokeRadius, frame.Paint.StrokeStyle);
            var offset = ((y * surface.Size.Width) + box.Left) * ImageSize.PixelBytes;
            var target = surface.Pixels.Slice(offset, masks.Length * ImageSize.PixelBytes);
            CompositeDashedRow(target, masks, box.Left, y, frame);
        }
    }

    /// <summary>Extends device bounds with transformed points.</summary>
    /// <param name="points">Local points contributing to the bounds.</param>
    /// <param name="transform">The local-to-device map.</param>
    /// <param name="minimum">The running componentwise minimum.</param>
    /// <param name="maximum">The running componentwise maximum.</param>
    private static void Extend(ReadOnlySpan<Vector2> points, Matrix3x2 transform, ref Vector2 minimum, ref Vector2 maximum)
    {
        foreach (var point in points)
        {
            var pixel = Vector2.Transform(point, transform);
            minimum = Vector2.Min(minimum, pixel);
            maximum = Vector2.Max(maximum, pixel);
        }
    }

    /// <summary>Resolves a solid colour and an optional gradient defined in this document.</summary>
    /// <param name="paint">The graphic's paint declaration.</param>
    /// <param name="shape">The geometry used for object-bounding-box units.</param>
    /// <param name="frame">The viewport and current colour.</param>
    /// <param name="context">The local paint-server index.</param>
    /// <param name="cancellationToken">Cancels paint resolution.</param>
    /// <returns>The colour or local gradient used to paint the shape.</returns>
    private static SvgResolvedPaint ResolvePaint(SvgPaint paint, in SvgShape shape, in SvgFrame frame, ref SvgSceneContext context, CancellationToken cancellationToken) =>
        new(paint.Resolve(frame.Style.Color), SvgGradient.Read(paint.Reference.Span, shape, frame.Viewport, ref context, cancellationToken));

    /// <summary>Composites one row, skipping transparent layer pixels.</summary>
    /// <param name="target">The backdrop row.</param>
    /// <param name="layer">The layer row.</param>
    /// <param name="opacity">The layer opacity.</param>
    private static void CompositeRow(Span<byte> target, ReadOnlySpan<byte> layer, float opacity)
    {
        for (var offset = 0; offset < layer.Length; offset += ImageSize.PixelBytes)
        {
            var source = layer[offset..];
            if (source[AlphaChannel] != 0)
            {
                Over(target[offset..], new(source[0], source[1], source[BlueChannel], source[AlphaChannel]), opacity, SvgSamples.AllLanes);
            }
        }
    }

    /// <summary>Bounds an extent before converting to a pixel index.</summary>
    /// <param name="value">The rounded pixel coordinate.</param>
    /// <param name="limit">The inclusive coordinate limit.</param>
    /// <returns>The clamped pixel index.</returns>
    private static int Limit(float value, int limit) => float.IsNaN(value) ? 0 : (int)Math.Clamp((double)value, 0, limit);

    /// <summary>Samples and composites one pixel of the fill and stroke.</summary>
    /// <param name="target">The pixel receiving the paint.</param>
    /// <param name="corners">The four rectangle vertices when its stroke is enabled.</param>
    /// <param name="device">The sample coordinates in device space.</param>
    /// <param name="center">The pixel centre before transformation.</param>
    /// <param name="frame">The inverse transform, clip and paint.</param>
    private static void BlendPixel(Span<byte> target, ReadOnlySpan<Vector2> corners, SvgSamples device, Vector2 center, in SvgRasterFrame frame)
    {
        var clip = frame.Clip is null ? SvgSamples.AllLanes : SvgClipCoverage.Intersect(frame.Clip, device);
        if (clip == 0)
        {
            return;
        }

        var samples = device.Transform(frame.Inverse);
        BlendFill(target, samples, center, frame, clip);

        if (frame.Paint.StrokeRadius <= 0)
        {
            return;
        }

        var candidates = frame.Interior is { } interior ? clip & ~samples.Inside(interior.Minimum, interior.Maximum) : clip;
        if (candidates == 0)
        {
            return;
        }

        var mask = SolidCoverage(corners, samples, frame);
        Paint(target, frame.Paint.Stroke, frame.Paint.StrokeOpacity, center, frame.Inverse, mask & candidates);
    }

    /// <summary>Paints the prepared dash masks over a row of fill.</summary>
    /// <param name="target">The destination row.</param>
    /// <param name="masks">The stroke masks for the row.</param>
    /// <param name="left">The first device column.</param>
    /// <param name="y">The device row.</param>
    /// <param name="frame">The resolved paint and shape.</param>
    private static void CompositeDashedRow(Span<byte> target, ReadOnlySpan<byte> masks, int left, int y, in SvgRasterFrame frame)
    {
        var fill = !frame.Paint.Fill.Empty;
        for (var column = 0; column < masks.Length; column++)
        {
            var stroke = masks[column];
            if (stroke == 0 && !fill)
            {
                continue;
            }

            var x = left + column;
            var device = SvgSamples.Pixel(x, y);
            var clip = frame.Clip is null ? SvgSamples.AllLanes : SvgClipCoverage.Intersect(frame.Clip, device);
            if (clip == 0)
            {
                continue;
            }

            var pixel = target.Slice(column * ImageSize.PixelBytes, ImageSize.PixelBytes);
            var center = new Vector2(x + Half, y + Half);
            if (fill)
            {
                BlendFill(pixel, device.Transform(frame.Inverse), center, frame, clip);
            }

            Paint(pixel, frame.Paint.Stroke, frame.Paint.StrokeOpacity, center, frame.Inverse, clip & stroke);
        }
    }

    /// <summary>Samples the filled region and composites its paint before the stroke.</summary>
    /// <param name="target">The destination pixel.</param>
    /// <param name="samples">The sample positions in the graphic's local space.</param>
    /// <param name="center">The device-space pixel center.</param>
    /// <param name="frame">The prepared shape and fill paint.</param>
    /// <param name="clip">The visible sample lanes.</param>
    private static void BlendFill(Span<byte> target, SvgSamples samples, Vector2 center, in SvgRasterFrame frame, uint clip)
    {
        if (frame.Paint.Fill.Empty)
        {
            return;
        }

        var mask = SampleFill(samples, frame, clip);
        Paint(target, frame.Paint.Fill, frame.Paint.FillOpacity, center, frame.Inverse, mask & clip);
    }

    /// <summary>Bypasses the contour winding test where all visible samples lie inside a known fill core.</summary>
    /// <param name="samples">The candidate locations in user space.</param>
    /// <param name="frame">The shape and winding rule.</param>
    /// <param name="clip">The visible sample lanes.</param>
    /// <returns>The filled sample lanes.</returns>
    private static uint SampleFill(SvgSamples samples, in SvgRasterFrame frame, uint clip)
    {
        if (frame.Shape.Rectangle is { } box)
        {
            return samples.Inside(box);
        }

        return frame.Shape.RoundedFill is { } rounded && rounded.TryCover(samples, clip, out var covered)
            ? covered
            : SvgFill.Coverage(frame.Shape.Contours, samples, frame.Paint.EvenOdd);
    }

    /// <summary>Samples the solid stroke of a rectangle or a general outline.</summary>
    /// <param name="corners">The rectangle vertices if the shape is a sharp rectangle.</param>
    /// <param name="samples">The candidate sample locations.</param>
    /// <param name="frame">The shape and the stroke settings.</param>
    /// <returns>The covered lanes.</returns>
    private static uint SolidCoverage(ReadOnlySpan<Vector2> corners, SvgSamples samples, in SvgRasterFrame frame) => frame.Shape.Rectangle.HasValue
        ? SvgStroke.Contour(corners, true, samples, frame.Paint.StrokeRadius, frame.Paint.StrokeStyle)
        : SvgStroke.Coverage(frame.Shape.Contours, samples, frame.Paint.StrokeRadius, frame.Paint.StrokeStyle);

    /// <summary>Blends paint using the gradient value at the pixel centre, if present.</summary>
    /// <param name="target">The destination pixel.</param>
    /// <param name="paint">The solid colour or gradient.</param>
    /// <param name="opacity">The fill or stroke opacity.</param>
    /// <param name="center">The device-space pixel centre.</param>
    /// <param name="inverse">The map from device space into the gradient's user space.</param>
    /// <param name="mask">The samples covered by the geometry.</param>
    private static void Paint(Span<byte> target, SvgResolvedPaint paint, float opacity, Vector2 center, Matrix3x2 inverse, uint mask)
    {
        if (mask == 0)
        {
            return;
        }

        var color = paint.Gradient is null ? paint.Color : paint.Gradient.Sample(Vector2.Transform(center, inverse));
        Over(target, color, opacity, mask);
    }

    /// <summary>Resolved paint parameters shared by all pixels of a graphic.</summary>
    /// <param name="Fill">The fill paint.</param>
    /// <param name="Stroke">The stroke paint.</param>
    /// <param name="StrokeRadius">The stroke half-width in user units.</param>
    /// <param name="FillOpacity">The opacity of the fill before element composition.</param>
    /// <param name="StrokeOpacity">The opacity of the stroke before element composition.</param>
    /// <param name="EvenOdd">Whether to use the even-odd fill rule.</param>
    /// <param name="StrokeStyle">The geometry of the stroke caps and joins.</param>
    private readonly record struct SvgRasterPaint(SvgResolvedPaint Fill, SvgResolvedPaint Stroke, float StrokeRadius, float FillOpacity, float StrokeOpacity, bool EvenOdd, SvgStrokeStyle StrokeStyle);

    /// <summary>A solid colour or resolved local gradient.</summary>
    /// <param name="Color">The solid or fallback colour.</param>
    /// <param name="Gradient">The optional gradient.</param>
    private readonly record struct SvgResolvedPaint(SvgColor Color, SvgGradientPaint? Gradient)
    {
        /// <summary>Gets a value indicating whether there is no visible paint.</summary>
        internal bool Empty => Gradient is null && Color.Alpha == 0;
    }

    /// <summary>Prepared coordinate and paint state for one rasterized graphic.</summary>
    /// <param name="Inverse">The map from device space to graphic coordinates.</param>
    /// <param name="Clip">The enclosing clips, if present.</param>
    /// <param name="Paint">The graphic's resolved paint.</param>
    /// <param name="Shape">The local geometry.</param>
    /// <param name="Interior">The region where a rectangle's stroke cannot contribute.</param>
    private readonly record struct SvgRasterFrame(Matrix3x2 Inverse, SvgClip? Clip, SvgRasterPaint Paint, SvgShape Shape, SvgRectangleStrokeInteriorBox? Interior);

    /// <summary>Presentation lengths and geometry needed only while preparing dashed edges.</summary>
    /// <param name="Array">The dash and gap lengths as specified.</param>
    /// <param name="Offset">The offset into the cycle at the start of a subpath.</param>
    /// <param name="Diagonal">The normalized viewport diagonal for percentages.</param>
    /// <param name="Transform">The local-to-device transform.</param>
    /// <param name="Margin">The device extent of the caps and joins.</param>
    private readonly record struct DashDrawing(SvgDashArray Array, SvgDashLength Offset, float Diagonal, Matrix3x2 Transform, Vector2 Margin);
}
