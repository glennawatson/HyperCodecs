// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Emf;

/// <summary>The caller's output buffer and the constraints that apply to each scan conversion.</summary>
internal readonly ref struct EmfSurface
{
    /// <summary>The offset from an integer coordinate to the middle of a pixel.</summary>
    private const double PixelCenter = 0.5;

    /// <summary>The number of scanline intersections to reserve on the stack.</summary>
    private const int StackIntersections = 64;

    /// <summary>The bit pattern for an opaque RGBA pixel's alpha channel.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The packed output pixels.</summary>
    private readonly Span<uint> _pixels;

    /// <summary>The pixel stride.</summary>
    private readonly int _width;

    /// <summary>The cancellation signal for rendering.</summary>
    private readonly CancellationToken _token;

    /// <summary>Initializes a new instance of the <see cref="EmfSurface"/> struct.</summary>
    /// <param name="pixels">The packed output pixels.</param>
    /// <param name="width">The pixel stride.</param>
    /// <param name="token">Cancels rendering.</param>
    internal EmfSurface(Span<uint> pixels, int width, CancellationToken token)
    {
        _pixels = pixels;
        _width = width;
        _token = token;
    }

    /// <summary>Gets the cancellation signal for operations sharing the surface.</summary>
    internal CancellationToken Cancellation => _token;

    /// <summary>Converts a boundary coordinate into a clipped pixel-centre interval endpoint.</summary>
    /// <param name="coordinate">The coordinate of the boundary.</param>
    /// <param name="minimum">The first permitted pixel.</param>
    /// <param name="maximum">The exclusive limit.</param>
    /// <returns>The first enclosed pixel at or after the boundary.</returns>
    internal static int Boundary(double coordinate, int minimum, int maximum) =>
        (int)Math.Clamp(Math.Ceiling(coordinate - PixelCenter), minimum, maximum);

    /// <summary>Writes a pixel if the transformed coordinate is inside the clip.</summary>
    /// <param name="point">The transformed point.</param>
    /// <param name="clip">The exclusive clip bounds.</param>
    /// <param name="color">The source COLORREF.</param>
    internal void SetPixel(EmfPoint point, EmfRectangle clip, uint color)
    {
        var x = Math.Round(point.X, MidpointRounding.AwayFromZero);
        var y = Math.Round(point.Y, MidpointRounding.AwayFromZero);
        if (x >= clip.Left && x < clip.Right && y >= clip.Top && y < clip.Bottom)
        {
            _pixels[((int)y * _width) + (int)x] = OpaquePixel(color);
        }
    }

    /// <summary>Fills a closed contour using the selected fill rule.</summary>
    /// <param name="points">The device-space vertices.</param>
    /// <param name="clip">The exclusive clip bounds.</param>
    /// <param name="color">The source COLORREF or null brush.</param>
    /// <param name="winding">Whether to apply nonzero winding.</param>
    internal void Fill(scoped ReadOnlySpan<EmfPoint> points, EmfRectangle clip, uint color, bool winding)
    {
        const int MinimumVertices = 3;
        if (color == EmfObject.Null || points.Length < MinimumVertices || clip.Left >= clip.Right || clip.Top >= clip.Bottom)
        {
            return;
        }

        var rented = points.Length > StackIntersections ? ArrayPool<EmfCrossing>.Shared.Rent(points.Length) : null;
        scoped Span<EmfCrossing> crossings = rented is null ? stackalloc EmfCrossing[StackIntersections] : rented.AsSpan(0, points.Length);
        try
        {
            FillRows(points, clip, OpaquePixel(color), winding, crossings);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<EmfCrossing>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Draws a connected series of segments.</summary>
    /// <param name="points">The device-space vertices.</param>
    /// <param name="state">The pen and active clipping region.</param>
    /// <param name="closed">Whether to connect the final point to the first.</param>
    internal void Stroke(scoped ReadOnlySpan<EmfPoint> points, in EmfDrawingState state, bool closed)
    {
        if (points.Length <= 1 || state.Pen.Color == EmfObject.Null)
        {
            return;
        }

        var penWidth = PenWidth(state);
        var previous = closed ? points[^1] : points[0];
        foreach (var point in points[(closed ? 0 : 1)..])
        {
            _token.ThrowIfCancellationRequested();
            StrokeLine(previous, point, state.Clip, state.Pen.Color, penWidth);
            previous = point;
        }
    }

    /// <summary>Draws a segment without its final pixel.</summary>
    /// <param name="start">The first device-space coordinate.</param>
    /// <param name="end">The ending device-space coordinate.</param>
    /// <param name="state">The pen and active clipping region.</param>
    internal void Line(EmfPoint start, EmfPoint end, in EmfDrawingState state)
    {
        if (state.Pen.Color != EmfObject.Null)
        {
            StrokeLine(start, end, state.Clip, state.Pen.Color, PenWidth(state));
        }
    }

    /// <summary>Gets the RGBA bytes of a clipped row segment.</summary>
    /// <param name="y">The row index.</param>
    /// <param name="first">The first column.</param>
    /// <param name="count">The number of columns.</param>
    /// <returns>The writable pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<byte> Row(int y, int first, int count) => MemoryMarshal.AsBytes(_pixels.Slice((y * _width) + first, count));

    /// <summary>Pairs edge intersections into clipped spans of pixels.</summary>
    /// <param name="row">The packed output row.</param>
    /// <param name="crossings">The sorted edge intersections.</param>
    /// <param name="clip">The active clip bounds.</param>
    /// <param name="pixel">The pixel to write.</param>
    /// <param name="winding">Whether to apply nonzero winding.</param>
    private static void FillRow(Span<uint> row, ReadOnlySpan<EmfCrossing> crossings, EmfRectangle clip, uint pixel, bool winding)
    {
        var coverage = 0;
        var left = 0;
        foreach (var crossing in crossings)
        {
            var right = Boundary(crossing.X, clip.Left, clip.Right);
            if (coverage != 0 && right > left)
            {
                row[left..right].Fill(pixel);
            }

            coverage = winding ? coverage + crossing.Direction : coverage ^ 1;
            left = right;
        }
    }

    /// <summary>Intersects a pixel-centred scanline with the half-open polygon edges.</summary>
    /// <param name="points">The device-space vertices.</param>
    /// <param name="y">The vertical pixel centre.</param>
    /// <param name="crossings">Receives crossing positions and directions.</param>
    /// <param name="token">Cancels processing large contours.</param>
    /// <returns>The number of crossings written.</returns>
    private static int FindCrossings(ReadOnlySpan<EmfPoint> points, double y, Span<EmfCrossing> crossings, CancellationToken token)
    {
        var count = 0;
        var previous = points[^1];
        foreach (var current in points)
        {
            token.ThrowIfCancellationRequested();
            if ((previous.Y <= y) != (current.Y <= y))
            {
                var ratio = (y - previous.Y) / (current.Y - previous.Y);
                var x = previous.X + (ratio * (current.X - previous.X));
                crossings[count] = new(x, current.Y > previous.Y ? 1 : -1);
                count++;
            }

            previous = current;
        }

        return count;
    }

    /// <summary>Converts a logical pen width into a device-space width.</summary>
    /// <param name="state">The active pen and transform.</param>
    /// <returns>The device-space width.</returns>
    private static double PenWidth(in EmfDrawingState state)
    {
        if (state.Pen.Width <= 1)
        {
            return 1;
        }

        var (scaleX, scaleY) = state.Map.Scale;
        var world = state.Map.World;
        return state.Pen.Width * Math.Max(double.Hypot(world.M11 * scaleX, world.M12 * scaleY), double.Hypot(world.M21 * scaleX, world.M22 * scaleY));
    }

    /// <summary>Converts a COLORREF to the native integer storing RGBA bytes.</summary>
    /// <param name="color">The packed COLORREF.</param>
    /// <returns>The packed opaque output pixel.</returns>
    private static uint OpaquePixel(uint color)
    {
        // The red, green, blue, alpha bytes are stored in little-endian order and then read in native order.
        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (color & EmfObject.White) | Opaque);
        return MemoryMarshal.Read<uint>(bytes);
    }

    /// <summary>Rasterizes the polygon rows that overlap the clipping rectangle.</summary>
    /// <param name="points">The device-space vertices.</param>
    /// <param name="clip">The exclusive clip bounds.</param>
    /// <param name="pixel">The packed output pixel.</param>
    /// <param name="winding">Whether to apply nonzero winding.</param>
    /// <param name="crossings">Scratch space sized for all contour edges.</param>
    private void FillRows(scoped ReadOnlySpan<EmfPoint> points, EmfRectangle clip, uint pixel, bool winding, scoped Span<EmfCrossing> crossings)
    {
        var top = points[0].Y;
        var bottom = top;
        foreach (var point in points[1..])
        {
            top = Math.Min(top, point.Y);
            bottom = Math.Max(bottom, point.Y);
        }

        var firstRow = Boundary(top, clip.Top, clip.Bottom);
        var endRow = Boundary(bottom, clip.Top, clip.Bottom);
        for (var row = firstRow; row < endRow; row++)
        {
            _token.ThrowIfCancellationRequested();
            var count = FindCrossings(points, row + PixelCenter, crossings, _token);
            var active = crossings[..count];
            active.Sort();
            FillRow(_pixels.Slice(row * _width, _width), active, clip, pixel, winding);
        }
    }

    /// <summary>Renders a one-pixel segment or a wider flat-ended stroke.</summary>
    /// <param name="start">The first endpoint.</param>
    /// <param name="end">The final endpoint.</param>
    /// <param name="clip">The active clip bounds.</param>
    /// <param name="color">The pen COLORREF.</param>
    /// <param name="penWidth">The device-space pen width.</param>
    private void StrokeLine(EmfPoint start, EmfPoint end, EmfRectangle clip, uint color, double penWidth)
    {
        if (penWidth <= 1)
        {
            EmfLine.Draw(_pixels, _width, OpaquePixel(color), clip, start, end, _token);
            return;
        }

        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;
        var length = double.Hypot(deltaX, deltaY);
        if (length is 0)
        {
            return;
        }

        var halfWidth = penWidth * PixelCenter;
        var normalX = -deltaY / length * halfWidth;
        var normalY = deltaX / length * halfWidth;
        Span<EmfPoint> outline =
        [
            new(start.X + normalX, start.Y + normalY),
            new(end.X + normalX, end.Y + normalY),
            new(end.X - normalX, end.Y - normalY),
            new(start.X - normalX, start.Y - normalY),
        ];
        Fill(outline, clip, color, winding: false);
    }
}
