// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Resolves SVG linear and radial paint servers into local gradient coordinates.</summary>
internal static class SvgGradient
{
    /// <summary>The default radial centre and radius in fractions of a viewport.</summary>
    private const float Midpoint = 0.5F;

    /// <summary>The maximum number of referenced paint servers in a template chain.</summary>
    private const int MaximumTemplates = 32;

    /// <summary>Reads a local linear or radial paint server, returning null for an unresolved reference.</summary>
    /// <param name="reference">The local paint-server identifier, if supplied.</param>
    /// <param name="shape">The geometry used by object-bounding-box coordinates.</param>
    /// <param name="viewport">The frame used by user-space percentages.</param>
    /// <param name="context">The document-local reference index.</param>
    /// <param name="cancellationToken">Cancels paint-server resolution.</param>
    /// <returns>The resolved gradient, or null when the reference does not name a gradient.</returns>
    internal static SvgGradientPaint? Read(ReadOnlySpan<char> reference, in SvgShape shape, SvgViewBox viewport, scoped ref SvgSceneContext context, CancellationToken cancellationToken)
    {
        if (reference.IsEmpty || context.Find(reference, cancellationToken) is not { } definition || !IsGradient(definition))
        {
            return null;
        }

        var radial = definition.Name == "radialGradient";
        var stops = new List<SvgGradientStop>();
        var attributes = ReadTemplates(definition, radial, stops, ref context, cancellationToken);
        var objectBounds = attributes.UserSpace != true;
        var coordinates = objectBounds ? new SvgViewBox(0, 0, 1, 1) : viewport;
        var transform = attributes.Transform ?? SvgTransforms.Read(default);
        if (objectBounds)
        {
            var box = SvgGeometry.ObjectBounds(shape, cancellationToken);
            transform *= Matrix3x2.CreateScale(box.Width, box.Height) * Matrix3x2.CreateTranslation(box.X, box.Y);
        }

        if (!Matrix3x2.Invert(transform, out var inverse))
        {
            stops.Clear();
        }

        var area = radial ? ReadRadial(attributes, coordinates) : ReadLinear(attributes, coordinates);
        return new(stops, area, inverse, attributes.Spread ?? SvgGradientSpread.Pad);
    }

    /// <summary>Reads inherited attributes and stops without retaining template XML.</summary>
    /// <param name="definition">The nearest gradient definition.</param>
    /// <param name="radial">Whether the resolved gradient uses radial coordinates.</param>
    /// <param name="stops">The destination for the nearest definition's stops.</param>
    /// <param name="context">The document-local reference index.</param>
    /// <param name="cancellationToken">Cancels traversal of the template chain.</param>
    /// <returns>The first defined value for each attribute in template order.</returns>
    private static GradientAttributes ReadTemplates(SvgDefinition definition, bool radial, List<SvgGradientStop> stops, scoped ref SvgSceneContext context, CancellationToken cancellationToken)
    {
        Span<int> visited = stackalloc int[MaximumTemplates];
        var attributes = default(GradientAttributes);
        for (var count = 0; count < visited.Length && !visited[..count].Contains(definition.Start); count++)
        {
            visited[count] = definition.Start;
            using var template = context.OpenReference(definition, cancellationToken);
            attributes = attributes.Read(template, radial);
            var href = SvgScene.LocalReference(template);
            if (stops.Count == 0)
            {
                AppendStops(template, stops, definition.Style.Color);
            }

            if (href.IsEmpty || context.Find(href, cancellationToken) is not { } next || !IsGradient(next))
            {
                break;
            }

            definition = next;
        }

        return attributes;
    }

    /// <summary>Tests for a supported SVG gradient definition.</summary>
    /// <param name="definition">The candidate paint-server definition.</param>
    /// <returns>True for linear and radial gradients.</returns>
    private static bool IsGradient(SvgDefinition definition) => definition.Name is "linearGradient" or "radialGradient";

    /// <summary>Reads stops in source order, raising nonmonotonic offsets to the preceding offset.</summary>
    /// <param name="template">The reader positioned on the gradient definition.</param>
    /// <param name="stops">The list receiving the colour stops.</param>
    /// <param name="inherited">The gradient definition's current colour.</param>
    private static void AppendStops(SvgXmlCursor template, List<SvgGradientStop> stops, SvgColor inherited)
    {
        if (template.IsEmptyElement)
        {
            return;
        }

        var minimum = 0F;
        var depth = template.Depth;
        while (template.MoveToChild(depth))
        {
            if (template.LocalName != "stop")
            {
                continue;
            }

            var offset = Math.Clamp(SvgLengths.Read(template.Attribute("offset").Span, 1, 0), minimum, 1);
            var color = ReadStopColor(template, inherited);
            stops.Add(new(offset, color));
            minimum = offset;
        }
    }

    /// <summary>Resolves the stop colour and alpha without inheriting paint from the referencing shape.</summary>
    /// <param name="stop">The reader positioned on a gradient stop.</param>
    /// <param name="inherited">The gradient definition's current colour.</param>
    /// <returns>The colour with the stop opacity applied.</returns>
    private static SvgColor ReadStopColor(SvgXmlCursor stop, SvgColor inherited)
    {
        var current = SvgColor.TryRead(SvgGeometry.Presentation(stop, "color"), out var local) ? local : inherited;
        var paint = SvgPaint.Read(SvgGeometry.PresentationMemory(stop, "stop-color"), SvgStyle.Initial.Fill);
        var color = paint.Resolve(current);
        var opacity = Math.Clamp(SvgLengths.Read(SvgGeometry.Presentation(stop, "stop-opacity"), 1, 1), 0, 1);
        return color with { Alpha = SvgColor.ToByte(color.Alpha * opacity) };
    }

    /// <summary>Builds the horizontal-by-default gradient axis.</summary>
    /// <param name="templates">The definition and its template chain.</param>
    /// <param name="coordinates">The length references in gradient space.</param>
    /// <returns>The starting point and axis direction.</returns>
    private static SvgGradientArea ReadLinear(in GradientAttributes templates, SvgViewBox coordinates)
    {
        var start = new Vector2(SvgLengths.Resolve(templates.FirstX, coordinates.Width, 0), SvgLengths.Resolve(templates.FirstY, coordinates.Height, 0));
        var end = new Vector2(SvgLengths.Resolve(templates.SecondX, coordinates.Width, coordinates.Width), SvgLengths.Resolve(templates.SecondY, coordinates.Height, 0));
        return new(false, start, end - start, 0, 0);
    }

    /// <summary>Builds the radial gradient's focal and outer circles.</summary>
    /// <param name="templates">The definition and its template chain.</param>
    /// <param name="coordinates">The length references in gradient space.</param>
    /// <returns>The focal and outer circles.</returns>
    private static SvgGradientArea ReadRadial(in GradientAttributes templates, SvgViewBox coordinates)
    {
        var diagonal = SvgGeometry.Diagonal(coordinates);
        var center = new Vector2(
            SvgLengths.Resolve(templates.FirstX, coordinates.Width, coordinates.Width * Midpoint),
            SvgLengths.Resolve(templates.FirstY, coordinates.Height, coordinates.Height * Midpoint));
        var radius = MathF.Max(0, SvgLengths.Resolve(templates.Radius, diagonal, diagonal * Midpoint));
        var focal = new Vector2(SvgLengths.Resolve(templates.SecondX, coordinates.Width, center.X), SvgLengths.Resolve(templates.SecondY, coordinates.Height, center.Y));
        var focalRadius = Math.Clamp(SvgLengths.Resolve(templates.FocalRadius, diagonal, 0), 0, radius);
        var offset = focal - center;
        var distance = offset.Length();
        var maximum = radius - focalRadius;
        if (distance > maximum && float.IsFinite(distance))
        {
            offset *= maximum / distance;
        }

        return new(true, center + offset, -offset, focalRadius, maximum);
    }

    /// <summary>
    /// The nearest supplied gradient properties, parsed where found. Each template's reader closes before the next opens, so values are
    /// kept parsed rather than as text; a null property is one no template has supplied yet.
    /// </summary>
    /// <param name="UserSpace">Whether gradientUnits is userSpaceOnUse.</param>
    /// <param name="Transform">The gradient's local transform.</param>
    /// <param name="Spread">The method for sampling outside the range.</param>
    /// <param name="FirstX">The start or outer circle's horizontal coordinate.</param>
    /// <param name="FirstY">The start or outer circle's vertical coordinate.</param>
    /// <param name="SecondX">The end or focal circle's horizontal coordinate.</param>
    /// <param name="SecondY">The end or focal circle's vertical coordinate.</param>
    /// <param name="Radius">The outer circle's radius.</param>
    /// <param name="FocalRadius">The focal circle's radius.</param>
    private readonly record struct GradientAttributes(
        bool? UserSpace,
        Matrix3x2? Transform,
        SvgGradientSpread? Spread,
        SvgPendingLength? FirstX,
        SvgPendingLength? FirstY,
        SvgPendingLength? SecondX,
        SvgPendingLength? SecondY,
        SvgPendingLength? Radius,
        SvgPendingLength? FocalRadius)
    {
        /// <summary>The point attributes of a linear gradient.</summary>
        private static readonly CoordinateNames LinearNames = new("x1", "y1", "x2", "y2");

        /// <summary>The centre and focal point attributes of a radial gradient.</summary>
        private static readonly CoordinateNames RadialNames = new("cx", "cy", "fx", "fy");

        /// <summary>Fills missing values from the current template.</summary>
        /// <param name="template">The cursor positioned on the template.</param>
        /// <param name="radial">Whether the resolved gradient is radial.</param>
        /// <returns>The merged properties.</returns>
        internal GradientAttributes Read(SvgXmlCursor template, bool radial) => ReadCoordinates(template, radial) with
        {
            UserSpace = UserSpace ?? ReadUserSpace(template),
            Transform = Transform ?? ReadTransform(template),
            Spread = Spread ?? ReadSpread(template),
        };

        /// <summary>Reads spreadMethod when the template supplies it.</summary>
        /// <param name="template">The cursor on the template.</param>
        /// <returns>The spread mode, defaulting to pad for an unknown value, or null when absent.</returns>
        private static SvgGradientSpread? ReadSpread(SvgXmlCursor template) =>
            template.TryAttribute("spreadMethod", out var value) ? SpreadMode(value.Span) : null;

        /// <summary>Resolves the handling of samples outside the gradient range.</summary>
        /// <param name="value">The spreadMethod value.</param>
        /// <returns>The spread mode, defaulting to pad.</returns>
        private static SvgGradientSpread SpreadMode(ReadOnlySpan<char> value) => value switch
        {
            "repeat" => SvgGradientSpread.Repeat,
            "reflect" => SvgGradientSpread.Reflect,
            _ => SvgGradientSpread.Pad,
        };

        /// <summary>Reads gradientUnits when the template supplies it.</summary>
        /// <param name="template">The cursor on the template.</param>
        /// <returns>Whether the units are userSpaceOnUse, or null when absent.</returns>
        private static bool? ReadUserSpace(SvgXmlCursor template) =>
            template.TryAttribute("gradientUnits", out var value) ? value.Span.SequenceEqual("userSpaceOnUse") : null;

        /// <summary>Reads gradientTransform when the template supplies it.</summary>
        /// <param name="template">The cursor on the template.</param>
        /// <returns>The transform, or null when absent.</returns>
        private static Matrix3x2? ReadTransform(SvgXmlCursor template) =>
            template.TryAttribute("gradientTransform", out var value) ? SvgTransforms.Read(value.Span) : null;

        /// <summary>Reads a length when the template supplies it.</summary>
        /// <param name="template">The cursor on the template.</param>
        /// <param name="name">The attribute name.</param>
        /// <returns>The parsed length, or null when absent.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static SvgPendingLength? ReadLength(SvgXmlCursor template, string name) =>
            template.TryAttribute(name, out var value) ? SvgLengths.Parse(value.Span) : null;

        /// <summary>Fills missing coordinates and radii from the current template.</summary>
        /// <param name="template">The cursor on the template.</param>
        /// <param name="radial">Whether the resolved gradient is radial, which picks the attribute names.</param>
        /// <returns>The merged properties.</returns>
        private GradientAttributes ReadCoordinates(SvgXmlCursor template, bool radial)
        {
            var names = radial ? RadialNames : LinearNames;
            return this with
            {
                FirstX = FirstX ?? ReadLength(template, names.FirstX),
                FirstY = FirstY ?? ReadLength(template, names.FirstY),
                SecondX = SecondX ?? ReadLength(template, names.SecondX),
                SecondY = SecondY ?? ReadLength(template, names.SecondY),
                Radius = Radius ?? ReadLength(template, "r"),
                FocalRadius = FocalRadius ?? ReadLength(template, "fr"),
            };
        }
    }

    /// <summary>The attribute names of a gradient's two points.</summary>
    /// <param name="FirstX">The start or centre's horizontal coordinate.</param>
    /// <param name="FirstY">The start or centre's vertical coordinate.</param>
    /// <param name="SecondX">The end or focal point's horizontal coordinate.</param>
    /// <param name="SecondY">The end or focal point's vertical coordinate.</param>
    private sealed record CoordinateNames(string FirstX, string FirstY, string SecondX, string SecondY);
}
