// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// A shape made of closed contours of straight and curved pieces, in pixel coordinates with pixel edges at whole numbers. Curves are
/// flattened into straight segments as they are added, within a quarter of a pixel, so drawing reads only segments. Every contour is
/// closed, as a filled shape needs. Build a path once and draw it many times; it is not safe to change from several threads.
/// </summary>
[DebuggerDisplay("ImagePath {SegmentCount} segments")]
public sealed class ImagePath
{
    /// <summary>How far a flattened curve may stray from the true curve, in pixels.</summary>
    private const float Tolerance = 0.25F;

    /// <summary>The most segments one curve flattens into.</summary>
    private const int MostCurveSteps = 1024;

    /// <summary>A quadratic's largest stray from one straight step, as a share of its second difference.</summary>
    private const float QuadraticError = 0.25F;

    /// <summary>A cubic's largest stray from one straight step, as a share of its larger second difference.</summary>
    private const float CubicError = 0.75F;

    /// <summary>The middle Bernstein weight of a cubic.</summary>
    private const float CubicMiddle = 3;

    /// <summary>The middle Bernstein weight of a quadratic.</summary>
    private const float QuadraticMiddle = 2;

    /// <summary>The share of a quarter ellipse's radius at which its Bézier control points lie.</summary>
    private const float EllipseControl = 0.5522848F;

    /// <summary>Half, for the largest corner radius.</summary>
    private const float Half = 0.5F;

    /// <summary>The segments.</summary>
    private readonly List<ImagePathSegment> _segments = [];

    /// <summary>The start of the current contour.</summary>
    private Vector2 _start;

    /// <summary>The current point.</summary>
    private Vector2 _current;

    /// <summary>Gets the number of straight segments, not counting the closing segment of the current contour.</summary>
    public int SegmentCount => _segments.Count;

    /// <summary>Gets the straight segments, closing the current contour first.</summary>
    /// <returns>The segments, valid until the path is next changed.</returns>
    public ReadOnlySpan<ImagePathSegment> GetSegments()
    {
        CloseFigure();
        return CollectionsMarshal.AsSpan(_segments);
    }

    /// <summary>Starts a new contour, closing the one before.</summary>
    /// <param name="point">The start.</param>
    /// <returns>This path.</returns>
    public ImagePath MoveTo(Vector2 point)
    {
        Move(point);
        return this;
    }

    /// <summary>Adds a straight line from the current point.</summary>
    /// <param name="point">The end.</param>
    /// <returns>This path.</returns>
    public ImagePath LineTo(Vector2 point)
    {
        Line(point);
        return this;
    }

    /// <summary>Adds a quadratic Bézier curve from the current point.</summary>
    /// <param name="control">The control point.</param>
    /// <param name="end">The end.</param>
    /// <returns>This path.</returns>
    public ImagePath QuadraticTo(Vector2 control, Vector2 end)
    {
        var start = _current;
        var steps = Steps((start - (control * QuadraticMiddle) + end).Length() * QuadraticError);
        for (var step = 1; step <= steps; step++)
        {
            var t = step / (float)steps;
            var u = 1 - t;
            Line((u * u * start) + (QuadraticMiddle * u * t * control) + (t * t * end));
        }

        return this;
    }

    /// <summary>Adds a cubic Bézier curve from the current point.</summary>
    /// <param name="first">The first control point.</param>
    /// <param name="second">The second control point.</param>
    /// <param name="end">The end.</param>
    /// <returns>This path.</returns>
    public ImagePath CubicTo(Vector2 first, Vector2 second, Vector2 end)
    {
        Cubic(first, second, end);
        return this;
    }

    /// <summary>Closes the current contour with a line back to its start.</summary>
    /// <returns>This path.</returns>
    public ImagePath Close()
    {
        CloseFigure();
        return this;
    }

    /// <summary>Adds a closed polygon through the points.</summary>
    /// <param name="points">The corners.</param>
    /// <returns>This path.</returns>
    public ImagePath AddPolygon(ReadOnlySpan<Vector2> points)
    {
        if (points.IsEmpty)
        {
            return this;
        }

        Move(points[0]);
        for (var index = 1; index < points.Length; index++)
        {
            Line(points[index]);
        }

        CloseFigure();
        return this;
    }

    /// <summary>Adds a closed rectangle, clockwise on screen.</summary>
    /// <param name="corner">The top-left corner.</param>
    /// <param name="size">The width and height.</param>
    /// <returns>This path.</returns>
    public ImagePath AddRectangle(Vector2 corner, Vector2 size)
    {
        var far = corner + size;
        Move(corner);
        Line(new(far.X, corner.Y));
        Line(far);
        Line(new(corner.X, far.Y));
        CloseFigure();
        return this;
    }

    /// <summary>Adds a closed rectangle with quarter-ellipse corners, clockwise on screen.</summary>
    /// <param name="corner">The top-left corner.</param>
    /// <param name="size">The width and height.</param>
    /// <param name="radius">The corner radius, limited to half the shorter side.</param>
    /// <returns>This path.</returns>
    public ImagePath AddRoundedRectangle(Vector2 corner, Vector2 size, float radius)
    {
        var r = MathF.Min(MathF.Max(radius, 0), MathF.Min(MathF.Abs(size.X), MathF.Abs(size.Y)) * Half);
        if (r <= 0)
        {
            return AddRectangle(corner, size);
        }

        var far = corner + size;
        var k = r * (1 - EllipseControl);
        Move(new(corner.X + r, corner.Y));
        Line(new(far.X - r, corner.Y));
        Cubic(new(far.X - k, corner.Y), new(far.X, corner.Y + k), new(far.X, corner.Y + r));
        Line(new(far.X, far.Y - r));
        Cubic(new(far.X, far.Y - k), new(far.X - k, far.Y), new(far.X - r, far.Y));
        Line(new(corner.X + r, far.Y));
        Cubic(new(corner.X + k, far.Y), new(corner.X, far.Y - k), new(corner.X, far.Y - r));
        Line(new(corner.X, corner.Y + r));
        Cubic(new(corner.X, corner.Y + k), new(corner.X + k, corner.Y), new(corner.X + r, corner.Y));
        CloseFigure();
        return this;
    }

    /// <summary>Adds a closed ellipse, clockwise on screen, from four cubic quarters.</summary>
    /// <param name="centre">The centre.</param>
    /// <param name="radii">The radius across and down.</param>
    /// <returns>This path.</returns>
    public ImagePath AddEllipse(Vector2 centre, Vector2 radii)
    {
        var k = radii * EllipseControl;
        var right = centre + new Vector2(radii.X, 0);
        var bottom = centre + new Vector2(0, radii.Y);
        var left = centre - new Vector2(radii.X, 0);
        var top = centre - new Vector2(0, radii.Y);
        Move(right);
        Cubic(right + new Vector2(0, k.Y), bottom + new Vector2(k.X, 0), bottom);
        Cubic(bottom - new Vector2(k.X, 0), left + new Vector2(0, k.Y), left);
        Cubic(left - new Vector2(0, k.Y), top - new Vector2(k.X, 0), top);
        Cubic(top + new Vector2(k.X, 0), right - new Vector2(0, k.Y), right);
        CloseFigure();
        return this;
    }

    /// <summary>Adds every segment of another path, moved by a transform.</summary>
    /// <param name="path">The path.</param>
    /// <param name="transform">The transform.</param>
    /// <returns>This path.</returns>
    public ImagePath AddPath(ImagePath path, Matrix3x2 transform)
    {
        ArgumentNullException.ThrowIfNull(path);
        CloseFigure();
        foreach (var segment in path.GetSegments())
        {
            Add(Vector2.Transform(segment.From, transform), Vector2.Transform(segment.To, transform));
        }

        return this;
    }

    /// <summary>Removes every segment and returns to the origin, keeping the memory for reuse.</summary>
    public void Clear()
    {
        _segments.Clear();
        _start = Vector2.Zero;
        _current = Vector2.Zero;
    }

    /// <summary>Adds a segment unless it has no length.</summary>
    /// <param name="from">The start.</param>
    /// <param name="to">The end.</param>
    internal void Add(Vector2 from, Vector2 to)
    {
        if (from != to)
        {
            _segments.Add(new(from, to));
        }
    }

    /// <summary>Gets the steps a curve with the given error at one step needs.</summary>
    /// <param name="error">The error of a single straight step.</param>
    /// <returns>The steps, at least one.</returns>
    private static int Steps(float error) =>
        float.IsFinite(error) ? Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(error / Tolerance)), 1, MostCurveSteps) : 1;

    /// <summary>Starts a new contour.</summary>
    /// <param name="point">The start.</param>
    private void Move(Vector2 point)
    {
        CloseFigure();
        _start = point;
        _current = point;
    }

    /// <summary>Adds a line from the current point.</summary>
    /// <param name="point">The end.</param>
    private void Line(Vector2 point)
    {
        Add(_current, point);
        _current = point;
    }

    /// <summary>Adds a flattened cubic from the current point.</summary>
    /// <param name="first">The first control point.</param>
    /// <param name="second">The second control point.</param>
    /// <param name="end">The end.</param>
    private void Cubic(Vector2 first, Vector2 second, Vector2 end)
    {
        var start = _current;
        var bend = MathF.Max((start - (first * QuadraticMiddle) + second).Length(), (first - (second * QuadraticMiddle) + end).Length());
        var steps = Steps(bend * CubicError);
        for (var step = 1; step <= steps; step++)
        {
            var t = step / (float)steps;
            var u = 1 - t;
            Line((u * u * u * start) + (CubicMiddle * u * u * t * first) + (CubicMiddle * u * t * t * second) + (t * t * t * end));
        }
    }

    /// <summary>Closes the current contour. A contour already closed gets no segment, since its closing line has no length.</summary>
    private void CloseFigure()
    {
        Add(_current, _start);
        _current = _start;
    }
}
