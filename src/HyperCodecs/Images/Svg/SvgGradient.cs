// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Xml;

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
        var objectBounds = attributes.Units != "userSpaceOnUse";
        var coordinates = objectBounds ? new SvgViewBox(0, 0, 1, 1) : viewport;
        var transform = SvgTransforms.Read(attributes.Transform);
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
        return new(stops, area, inverse, ReadSpread(attributes.Spread));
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
            attributes = attributes.Read(template.Element, radial);
            var href = SvgScene.LocalReference(template.Element);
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
        var element = template.Element;
        if (element.IsEmptyElement)
        {
            return;
        }

        var minimum = 0F;
        var depth = element.Depth;
        while (template.MoveToChild(depth))
        {
            if (element.LocalName != "stop")
            {
                continue;
            }

            var offset = Math.Clamp(SvgLengths.Read(element.GetAttribute("offset"), 1, 0), minimum, 1);
            var color = ReadStopColor(element, inherited);
            stops.Add(new(offset, color));
            minimum = offset;
        }
    }

    /// <summary>Resolves the stop colour and alpha without inheriting paint from the referencing shape.</summary>
    /// <param name="stop">The reader positioned on a gradient stop.</param>
    /// <param name="inherited">The gradient definition's current colour.</param>
    /// <returns>The colour with the stop opacity applied.</returns>
    private static SvgColor ReadStopColor(XmlReader stop, SvgColor inherited)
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
        var start = new Vector2(SvgLengths.Read(templates.FirstX, coordinates.Width, 0), SvgLengths.Read(templates.FirstY, coordinates.Height, 0));
        var end = new Vector2(SvgLengths.Read(templates.SecondX, coordinates.Width, coordinates.Width), SvgLengths.Read(templates.SecondY, coordinates.Height, 0));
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
            SvgLengths.Read(templates.FirstX, coordinates.Width, coordinates.Width * Midpoint),
            SvgLengths.Read(templates.FirstY, coordinates.Height, coordinates.Height * Midpoint));
        var radius = MathF.Max(0, SvgLengths.Read(templates.Radius, diagonal, diagonal * Midpoint));
        var focal = new Vector2(SvgLengths.Read(templates.SecondX, coordinates.Width, center.X), SvgLengths.Read(templates.SecondY, coordinates.Height, center.Y));
        var focalRadius = Math.Clamp(SvgLengths.Read(templates.FocalRadius, diagonal, 0), 0, radius);
        var offset = focal - center;
        var distance = offset.Length();
        var maximum = radius - focalRadius;
        if (distance > maximum && float.IsFinite(distance))
        {
            offset *= maximum / distance;
        }

        return new(true, center + offset, -offset, focalRadius, maximum);
    }

    /// <summary>Resolves the handling of samples outside the gradient range.</summary>
    /// <param name="value">The optional spreadMethod value.</param>
    /// <returns>The spread mode, defaulting to pad.</returns>
    private static SvgGradientSpread ReadSpread(string? value) => value switch
    {
        "repeat" => SvgGradientSpread.Repeat,
        "reflect" => SvgGradientSpread.Reflect,
        _ => SvgGradientSpread.Pad,
    };

    /// <summary>The nearest supplied gradient properties.</summary>
    /// <param name="Units">The gradient coordinate units.</param>
    /// <param name="Transform">The gradient's local transform.</param>
    /// <param name="Spread">The method for sampling outside the range.</param>
    /// <param name="FirstX">The start or outer circle's horizontal coordinate.</param>
    /// <param name="FirstY">The start or outer circle's vertical coordinate.</param>
    /// <param name="SecondX">The end or focal circle's horizontal coordinate.</param>
    /// <param name="SecondY">The end or focal circle's vertical coordinate.</param>
    /// <param name="Radius">The outer circle's radius.</param>
    /// <param name="FocalRadius">The focal circle's radius.</param>
    private readonly record struct GradientAttributes(
        string? Units,
        string? Transform,
        string? Spread,
        string? FirstX,
        string? FirstY,
        string? SecondX,
        string? SecondY,
        string? Radius,
        string? FocalRadius)
    {
        /// <summary>Fills missing values from the current template.</summary>
        /// <param name="template">The XML reader positioned on the template.</param>
        /// <param name="radial">Whether the resolved gradient is radial.</param>
        /// <returns>The merged properties.</returns>
        internal GradientAttributes Read(XmlReader template, bool radial) => this with
        {
            Units = Units ?? template.GetAttribute("gradientUnits"),
            Transform = Transform ?? template.GetAttribute("gradientTransform"),
            Spread = Spread ?? template.GetAttribute("spreadMethod"),
            FirstX = FirstX ?? Coordinate(template, radial, "x1", "cx"),
            FirstY = FirstY ?? Coordinate(template, radial, "y1", "cy"),
            SecondX = SecondX ?? Coordinate(template, radial, "x2", "fx"),
            SecondY = SecondY ?? Coordinate(template, radial, "y2", "fy"),
            Radius = Radius ?? template.GetAttribute("r"),
            FocalRadius = FocalRadius ?? template.GetAttribute("fr"),
        };

        /// <summary>Reads the coordinate appropriate to the resolved gradient type.</summary>
        /// <param name="template">The XML reader positioned on the current template.</param>
        /// <param name="radial">Whether the resolved gradient is radial.</param>
        /// <param name="linearName">The attribute used by linear gradients.</param>
        /// <param name="radialName">The attribute used by radial gradients.</param>
        /// <returns>The coordinate when the template supplies it.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string? Coordinate(XmlReader template, bool radial, string linearName, string radialName) =>
            template.GetAttribute(radial ? radialName : linearName);
    }
}
