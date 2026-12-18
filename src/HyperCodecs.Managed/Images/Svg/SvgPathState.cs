// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>Tracks the current and preceding control points while reading a path.</summary>
internal sealed class SvgPathState
{
    /// <summary>The unfinished subpath.</summary>
    private List<Vector2> _points = [];

    /// <summary>The control point of the preceding Bézier segment.</summary>
    private Vector2 _control;

    /// <summary>The current subpath's initial point.</summary>
    private Vector2 _start;

    /// <summary>Gets the completed subpaths.</summary>
    internal List<SvgContour> Contours { get; } = [];

    /// <summary>Gets the current path position.</summary>
    internal Vector2 Current { get; private set; }

    /// <summary>Gets or sets the last path command in upper case.</summary>
    internal char Previous { get; set; }

    /// <summary>Moves without drawing and starts a fresh subpath.</summary>
    /// <param name="point">The first point of the new subpath.</param>
    internal void Move(Vector2 point)
    {
        Finish(false);
        Current = point;
        _start = point;
        _points.Add(point);
        Previous = 'M';
    }

    /// <summary>Closes the subpath and moves back to its initial point.</summary>
    internal void Close()
    {
        Finish(true);
        Current = _start;
        Previous = 'Z';
    }

    /// <summary>Appends a straight line to the current subpath.</summary>
    /// <param name="point">The endpoint.</param>
    internal void Line(Vector2 point)
    {
        StartSegment().Add(point);
        Current = point;
    }

    /// <summary>Gets the active point list, starting a new subpath after close if necessary.</summary>
    /// <returns>The mutable list for the active subpath.</returns>
    internal List<Vector2> StartSegment()
    {
        if (_points.Count == 0)
        {
            _start = Current;
            _points.Add(Current);
        }

        return _points;
    }

    /// <summary>Records the end and control point of a curved segment.</summary>
    /// <param name="current">The curve endpoint.</param>
    /// <param name="control">The control point that precedes the endpoint.</param>
    internal void SetCurveEnd(Vector2 current, Vector2 control)
    {
        Current = current;
        _control = control;
    }

    /// <summary>Reflects the previous control point only after a compatible curve.</summary>
    /// <param name="first">The compatible ordinary curve command.</param>
    /// <param name="second">The compatible smooth curve command.</param>
    /// <returns>The reflected point, or the current point after a different command.</returns>
    internal Vector2 Reflect(char first, char second) =>
        Previous == first || Previous == second ? Current + (Current - _control) : Current;

    /// <summary>Moves the active subpath to the finished outlines.</summary>
    /// <param name="closed">Whether to stroke the implicit closing edge.</param>
    internal void Finish(bool closed)
    {
        if (_points.Count == 0)
        {
            return;
        }

        Contours.Add(new(_points, closed));
        _points = [];
    }

    /// <summary>Copies the path so a later edit cannot change saved graphics state.</summary>
    /// <returns>The independent working path.</returns>
    internal SvgPathState Copy()
    {
        var copy = new SvgPathState { Current = Current, Previous = Previous, _control = _control, _start = _start, _points = new(_points) };
        foreach (var contour in Contours)
        {
            copy.Contours.Add(new(new(contour.Points), contour.Closed));
        }

        return copy;
    }
}
