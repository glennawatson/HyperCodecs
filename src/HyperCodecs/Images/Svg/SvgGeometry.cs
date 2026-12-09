// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>Converts static SVG geometry to contours in local user coordinates.</summary>
internal static class SvgGeometry
{
    /// <summary>Half of a dimension.</summary>
    private const float Half = 0.5F;

    /// <summary>The number of quarter turns in an ellipse.</summary>
    private const int Quarters = 4;

    /// <summary>The index of the quadrant that begins at a half turn.</summary>
    private const int HalfTurnQuadrant = 2;

    /// <summary>The points approximating one quarter of a circle.</summary>
    private const int QuarterSteps = 16;

    /// <summary>Reads one supported graphic element's outline.</summary>
    /// <param name="element">The element that defines the geometry.</param>
    /// <param name="frame">The viewport used by percentage lengths.</param>
    /// <param name="cancellationToken">Cancels reading paths and point lists.</param>
    /// <returns>The shape in local coordinates.</returns>
    internal static SvgShape Read(XmlReader element, SvgViewBox frame, CancellationToken cancellationToken)
    {
        var name = element.LocalName;
        if (name == "rect")
        {
            return Rectangle(element, frame);
        }

        if (name == "circle")
        {
            return new(Ellipse(element, frame, true), null);
        }

        if (name == "ellipse")
        {
            return new(Ellipse(element, frame, false), null);
        }

        if (name == "line")
        {
            return new(Line(element, frame), null);
        }

        if (name == "polygon")
        {
            return new(Polygon(element, true, cancellationToken), null);
        }

        if (name == "polyline")
        {
            return new(Polygon(element, false, cancellationToken), null);
        }

        return name == "path" ? new(SvgPath.Read(element.GetAttribute("d"), cancellationToken), null) : default;
    }

    /// <summary>Tests whether an SVG element has a supported shape or path outline.</summary>
    /// <param name="name">The local element name.</param>
    /// <returns>True for a supported geometry element.</returns>
    internal static bool IsShape(string name) => name == "rect" || name == "circle" || name == "ellipse" || name == "line" || name == "polygon" || name == "polyline" || name == "path";

    /// <summary>Reads a geometry length from an attribute or the SVG 2 inline style.</summary>
    /// <param name="element">The element with the attribute and inline style.</param>
    /// <param name="name">The attribute and CSS property name.</param>
    /// <param name="relative">The length corresponding to a percentage of 100.</param>
    /// <param name="fallback">The default when the property is missing or invalid.</param>
    /// <returns>The length in viewport user units.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float Length(XmlReader element, string name, float relative, float fallback) => SvgLengths.Read(Presentation(element, name), relative, fallback);

    /// <summary>Reads a property from inline style before its presentation attribute.</summary>
    /// <param name="element">The element supplying local declarations.</param>
    /// <param name="name">The property and attribute name.</param>
    /// <returns>The local declaration value, or an empty span when absent.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<char> Presentation(XmlReader element, string name) => PresentationMemory(element, name).Span;

    /// <summary>Gets the local presentation value as a slice of its attribute or inline style.</summary>
    /// <param name="element">The element supplying local declarations.</param>
    /// <param name="name">The property and attribute name.</param>
    /// <returns>The local declaration value, or empty memory when absent.</returns>
    internal static ReadOnlyMemory<char> PresentationMemory(XmlReader element, string name)
    {
        var inline = Inline(element, name);
        return inline.IsEmpty ? element.GetAttribute(name).AsMemory() : inline;
    }

    /// <summary>Gets the normalized viewport diagonal used for isotropic percentages.</summary>
    /// <param name="frame">The viewport user-coordinate dimensions.</param>
    /// <returns>The diagonal divided by the square root of two.</returns>
    internal static float Diagonal(SvgViewBox frame) =>
        new Vector2(frame.Width, frame.Height).Length() / MathF.Sqrt(HalfTurnQuadrant);

    /// <summary>Reads the author's calibrated outline length under SVG 2 §9.6.</summary>
    /// <param name="element">The graphic declaring the path length.</param>
    /// <returns>The specified length, or NaN without a valid declaration.</returns>
    internal static float AuthorPathLength(XmlReader element)
    {
        var css = Inline(element, "path-length").Span;
        if (css.SequenceEqual("none"))
        {
            return float.NaN;
        }

        var length = css.EndsWith("%", StringComparison.Ordinal) ? float.NaN : SvgLengths.Read(css, 1, float.NaN);
        if (length >= 0)
        {
            return length;
        }

        var attribute = element.GetAttribute("pathLength");
        return float.TryParse(attribute, NumberStyles.Float, CultureInfo.InvariantCulture, out length) && length >= 0 && float.IsFinite(length) ? length : float.NaN;
    }

    /// <summary>Bounds the outline before adding stroke, any local clip, or a transform.</summary>
    /// <param name="shape">The graphic's local geometry.</param>
    /// <param name="cancellationToken">Cancels scanning outline points.</param>
    /// <returns>The object box, or an empty box for missing or unrepresentable points.</returns>
    internal static SvgViewBox ObjectBounds(in SvgShape shape, CancellationToken cancellationToken)
    {
        if (shape.Rectangle is { } box)
        {
            return FromExtrema(new(box.X, box.Y), new(box.X + box.Width, box.Y + box.Height));
        }

        if (shape.Contours is not { } contours)
        {
            return default;
        }

        var minimum = new Vector2(float.PositiveInfinity);
        var maximum = new Vector2(float.NegativeInfinity);
        foreach (var contour in contours)
        {
            foreach (var point in contour.Points)
            {
                cancellationToken.ThrowIfCancellationRequested();
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
        }

        return FromExtrema(minimum, maximum);
    }

    /// <summary>Writes the four corners in SVG path order.</summary>
    /// <param name="box">The rectangle to expand.</param>
    /// <param name="points">The four corner slots.</param>
    internal static void Corners(SvgViewBox box, Span<Vector2> points)
    {
        const int BottomRight = 2;
        var right = box.X + box.Width;
        var bottom = box.Y + box.Height;
        points[0] = new(box.X, box.Y);
        points[1] = new(right, box.Y);
        points[BottomRight] = new(right, bottom);
        points[^1] = new(box.X, bottom);
    }

    /// <summary>Gets the last inline declaration for the requested geometry property.</summary>
    /// <param name="element">The element containing the style declaration.</param>
    /// <param name="name">The CSS property to locate.</param>
    /// <returns>The declaration value, or empty memory.</returns>
    private static ReadOnlyMemory<char> Inline(XmlReader element, string name)
    {
        ReadOnlyMemory<char> value = default;
        var declarations = element.GetAttribute("style").AsMemory();
        foreach (var range in declarations.Span.Split(';'))
        {
            var declaration = declarations[range];
            var colon = declaration.Span.IndexOf(':');
            if (colon >= 0 && declaration.Span[..colon].Trim().SequenceEqual(name))
            {
                value = declaration[(colon + 1)..].Trim();
            }
        }

        return value;
    }

    /// <summary>Returns the finite box spanned by the extrema.</summary>
    /// <param name="minimum">The componentwise minimum.</param>
    /// <param name="maximum">The componentwise maximum.</param>
    /// <returns>The box, or an empty box for unrepresentable points.</returns>
    private static SvgViewBox FromExtrema(Vector2 minimum, Vector2 maximum)
    {
        var extent = maximum - minimum;
        return float.IsFinite(extent.X) && float.IsFinite(extent.Y) ? new(minimum.X, minimum.Y, extent.X, extent.Y) : default;
    }

    /// <summary>Reads a local rectangle as specified in SVG 2, section 10.2.</summary>
    /// <param name="element">The rectangle element.</param>
    /// <param name="frame">The viewport used by percentage lengths.</param>
    /// <returns>The rectangle, its rounded contour, or an empty shape.</returns>
    private static SvgShape Rectangle(XmlReader element, SvgViewBox frame)
    {
        var x = Length(element, "x", frame.Width, 0);
        var y = Length(element, "y", frame.Height, 0);
        var width = Length(element, "width", frame.Width, 0);
        var height = Length(element, "height", frame.Height, 0);
        if (width <= 0 || height <= 0)
        {
            return default;
        }

        var radiusX = Length(element, "rx", frame.Width, float.NaN);
        var radiusY = Length(element, "ry", frame.Height, float.IsNaN(radiusX) ? 0 : radiusX);
        radiusX = Math.Clamp(float.IsNaN(radiusX) ? radiusY : radiusX, 0, width * Half);
        radiusY = Math.Clamp(radiusY, 0, height * Half);
        var box = new SvgViewBox(x, y, width, height);
        if (radiusX == 0 || radiusY == 0)
        {
            return SharpRectangle(box);
        }

        var radii = new Vector2(radiusX, radiusY);
        return new([new(RoundedRectangle(box, radii), true)], null) { RoundedFill = new(box, radii) };
    }

    /// <summary>Keeps contour arithmetic for extreme coordinates that cannot use the box sample test.</summary>
    /// <param name="box">The rectangle in local units.</param>
    /// <returns>The analytical box or the equivalent four-edge path.</returns>
    private static SvgShape SharpRectangle(SvgViewBox box)
    {
        var right = box.X + box.Width;
        var bottom = box.Y + box.Height;
        var rise = bottom - box.Y;
        return float.IsFinite(right) && float.IsFinite(rise) && rise > float.Epsilon
            ? new(null, box)
            : new([new([new(box.X, box.Y), new(right, box.Y), new(right, bottom), new(box.X, bottom)], true)], null);
    }

    /// <summary>Approximates the four quarter-ellipse corners.</summary>
    /// <param name="box">The bounding box of the rectangle.</param>
    /// <param name="radii">The corner radii.</param>
    /// <returns>The perimeter points in drawing order.</returns>
    private static List<Vector2> RoundedRectangle(SvgViewBox box, Vector2 radii)
    {
        var left = box.X + radii.X;
        var right = box.X + box.Width - radii.X;
        var top = box.Y + radii.Y;
        var bottom = box.Y + box.Height - radii.Y;

        // SVG 2 §10.2 begins the rounded rectangle on the left end of its top straight edge.
        var path = new List<Vector2>(Quarters * (QuarterSteps + 1)) { new(left, box.Y) };
        Arc(path, new(right, top), radii, -1);
        Arc(path, new(right, bottom), radii, 0);
        Arc(path, new(left, bottom), radii, 1);
        Arc(path, new(left, top), radii, HalfTurnQuadrant);
        return path;
    }

    /// <summary>Appends a quarter-ellipse indexed by its starting quadrant.</summary>
    /// <param name="points">The outline receiving the arc.</param>
    /// <param name="center">The centre of the corner ellipse.</param>
    /// <param name="radii">The ellipse radii.</param>
    /// <param name="quadrant">The starting angle in quarter turns.</param>
    private static void Arc(List<Vector2> points, Vector2 center, Vector2 radii, int quadrant)
    {
        var lastStep = quadrant == HalfTurnQuadrant ? QuarterSteps - 1 : QuarterSteps;
        for (var i = 0; i <= lastStep; i++)
        {
            var angle = (quadrant + ((float)i / QuarterSteps)) * MathF.Tau / Quarters;
            points.Add(center + (radii * new Vector2(MathF.Cos(angle), MathF.Sin(angle))));
        }
    }

    /// <summary>Approximates a circle or an axis-aligned ellipse.</summary>
    /// <param name="element">The graphic element.</param>
    /// <param name="frame">The viewport used by percentage lengths.</param>
    /// <param name="circle">Whether the shape uses a single radius.</param>
    /// <returns>The closed contour, or no contour for an empty shape.</returns>
    private static List<SvgContour> Ellipse(XmlReader element, SvgViewBox frame, bool circle)
    {
        var center = new Vector2(Length(element, "cx", frame.Width, 0), Length(element, "cy", frame.Height, 0));
        var radiusX = circle ? Length(element, "r", Diagonal(frame), 0) : Length(element, "rx", frame.Width, 0);
        var radiusY = circle ? radiusX : Length(element, "ry", frame.Height, 0);
        if (radiusX <= 0 || radiusY <= 0)
        {
            return [];
        }

        const int steps = QuarterSteps * Quarters;
        var points = new List<Vector2>(steps);
        for (var i = 0; i < steps; i++)
        {
            var angle = i * MathF.Tau / steps;
            points.Add(center + new Vector2(radiusX * MathF.Cos(angle), radiusY * MathF.Sin(angle)));
        }

        return [new(points, true)];
    }

    /// <summary>Reads an open two-point contour.</summary>
    /// <param name="element">The line element.</param>
    /// <param name="frame">The viewport used by percentage lengths.</param>
    /// <returns>The contour containing the two endpoints.</returns>
    private static List<SvgContour> Line(XmlReader element, SvgViewBox frame) =>
        [new(
            [new(Length(element, "x1", frame.Width, 0), Length(element, "y1", frame.Height, 0)),
             new(Length(element, "x2", frame.Width, 0), Length(element, "y2", frame.Height, 0))],
            false)];

    /// <summary>Reads the point pairs of a polygon or polyline.</summary>
    /// <param name="element">The element containing the points list.</param>
    /// <param name="closed">Whether the outline closes.</param>
    /// <param name="cancellationToken">Cancels point-list parsing.</param>
    /// <returns>The contour in source order.</returns>
    private static List<SvgContour> Polygon(XmlReader element, bool closed, CancellationToken cancellationToken)
    {
        var numbers = new SvgNumbers(element.GetAttribute("points"));
        var points = new List<Vector2>();
        while (!numbers.Finished)
        {
            cancellationToken.ThrowIfCancellationRequested();
            points.Add(numbers.Point());
        }

        return [new(points, closed)];
    }
}
