// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>Resolves local SVG clip-path geometry before pixel processing.</summary>
internal static class SvgClipPaths
{
    /// <summary>The opening token of a CSS URL function.</summary>
    private const string UrlOpen = "url(";

    /// <summary>Attaches a local clip path to the element's inherited clips.</summary>
    /// <param name="element">The graphic or container that declares the clip.</param>
    /// <param name="frame">The element's local transform, viewport and inherited clip.</param>
    /// <param name="shape">The unclipped shape when the element is a single graphic.</param>
    /// <param name="context">The local references and expansion limits.</param>
    /// <param name="cancellationToken">Cancels resolving clipping geometry.</param>
    /// <returns>The frame with the local clip, if it resolves.</returns>
    internal static SvgFrame Apply(XmlReader element, in SvgFrame frame, in SvgShape shape, scoped ref SvgSceneContext context, CancellationToken cancellationToken)
    {
        var space = new ClipSpace(frame.Viewport, frame.Transform);
        var path = Resolve(element, space, shape, ref context, cancellationToken);
        return path is null ? frame : frame with { Clip = new(default, default, path, frame.Clip) };
    }

    /// <summary>Resolves a same-document clip, ignoring invalid and circular references.</summary>
    /// <param name="element">The element referencing a clip path.</param>
    /// <param name="space">The referencing element's user space.</param>
    /// <param name="shape">The geometry used by object-bounding-box clips, when available.</param>
    /// <param name="context">The document's identifier index and active expansion state.</param>
    /// <param name="cancellationToken">Cancels expanding clip definitions.</param>
    /// <returns>The resolved geometry, or null when no local clip applies.</returns>
    private static SvgClipPath? Resolve(XmlReader element, in ClipSpace space, in SvgShape shape, scoped ref SvgSceneContext context, CancellationToken cancellationToken)
    {
        var fragment = ReadFragment(SvgGeometry.Presentation(element, "clip-path"));
        if (fragment.IsEmpty || context.Find(fragment, cancellationToken) is not { Name: "clipPath" } definition)
        {
            return null;
        }

        if (!context.EnterReference(definition.Start))
        {
            return null;
        }

        try
        {
            using var reference = context.OpenReference(definition, cancellationToken);
            var definitionSpace = DefinitionSpace(reference.Element, space, shape, cancellationToken);
            return definitionSpace is { } units ? Build(reference, units, definition.Style, ref context, cancellationToken) : null;
        }
        finally
        {
            context.LeaveReference();
        }
    }

    /// <summary>Extracts only a fragment-only CSS URL so other documents are never opened.</summary>
    /// <param name="value">The clip-path declaration.</param>
    /// <returns>The local identifier, or an empty span for other syntax.</returns>
    private static ReadOnlySpan<char> ReadFragment(ReadOnlySpan<char> value)
    {
        value = value.Trim();
        if (!value.StartsWith(UrlOpen, StringComparison.OrdinalIgnoreCase) || value[^1] != ')')
        {
            return [];
        }

        var reference = value[UrlOpen.Length..^1].Trim();
        if (reference.Length > 1 && reference[0] is '\'' or '"' && reference[^1] == reference[0])
        {
            reference = reference[1..^1];
        }

        return reference.Length > 1 && reference[0] == '#' ? reference[1..] : [];
    }

    /// <summary>Maps clip definition coordinates to the referencing graphic's user space.</summary>
    /// <param name="element">The target clipPath element.</param>
    /// <param name="target">The current user space of the referencing element.</param>
    /// <param name="shape">The graphic's shape for object-bounding-box units.</param>
    /// <param name="cancellationToken">Cancels computing object bounds.</param>
    /// <returns>The transformed clip space, or null when box units cannot be resolved.</returns>
    private static ClipSpace? DefinitionSpace(XmlReader element, in ClipSpace target, in SvgShape shape, CancellationToken cancellationToken)
    {
        var local = SvgTransforms.Local(element);
        if (element.GetAttribute("clipPathUnits") != "objectBoundingBox")
        {
            return target with { Transform = local * target.Transform };
        }

        var bounds = SvgGeometry.ObjectBounds(shape, cancellationToken);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        var box = Matrix3x2.CreateScale(bounds.Width, bounds.Height) * Matrix3x2.CreateTranslation(bounds.X, bounds.Y);
        return new ClipSpace(new(0, 0, 1, 1), local * box * target.Transform);
    }

    /// <summary>Builds the union of visible shape silhouettes and the clip on their definition.</summary>
    /// <param name="definition">The reader positioned on the clipPath.</param>
    /// <param name="space">The clipPath's transformed coordinate system.</param>
    /// <param name="style">The inherited properties of the clip definition.</param>
    /// <param name="context">The document state for resolving nested references.</param>
    /// <param name="cancellationToken">Cancels reading clip children.</param>
    /// <returns>The resolved path, which may have an empty silhouette.</returns>
    private static SvgClipPath Build(SvgXmlCursor definition, in ClipSpace space, SvgDefinitionStyle style, scoped ref SvgSceneContext context, CancellationToken cancellationToken)
    {
        var shapes = new List<SvgClipShape>();
        var element = definition.Element;
        var intersection = Resolve(element, space, default, ref context, cancellationToken);
        if (!element.IsEmptyElement)
        {
            var depth = element.Depth;
            while (definition.MoveToChild(depth))
            {
                context.Visit();
                if (SvgGeometry.IsShape(element.LocalName) && ReadShape(element, space, style, ref context, cancellationToken) is { } shape)
                {
                    shapes.Add(shape);
                }
            }
        }

        return new(shapes, intersection);
    }

    /// <summary>Reads a clip child's unpainted geometry, transform, winding rule and own clip.</summary>
    /// <param name="child">The clip shape or path.</param>
    /// <param name="parent">The clip definition's user space.</param>
    /// <param name="style">The clip definition's inherited properties.</param>
    /// <param name="context">The document references.</param>
    /// <param name="cancellationToken">Cancels geometry and bounds processing.</param>
    /// <returns>The prepared silhouette, or null for empty or singular geometry.</returns>
    private static SvgClipShape? ReadShape(XmlReader child, in ClipSpace parent, SvgDefinitionStyle style, scoped ref SvgSceneContext context, CancellationToken cancellationToken)
    {
        var computed = style.Read(child);
        if (!computed.Visible || SvgGeometry.Presentation(child, "display").Trim().SequenceEqual("none"))
        {
            return null;
        }

        var transform = SvgTransforms.Local(child) * parent.Transform;
        if (!Matrix3x2.Invert(transform, out var inverse))
        {
            return null;
        }

        var geometry = SvgGeometry.Read(child, parent.Viewport, cancellationToken);
        var bounds = SvgGeometry.ObjectBounds(geometry, cancellationToken);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        var space = parent with { Transform = transform };
        var intersection = Resolve(child, space, geometry, ref context, cancellationToken);
        var minimum = new Vector2(bounds.X, bounds.Y);
        var maximum = new Vector2(bounds.X + bounds.Width, bounds.Y + bounds.Height);
        if (geometry.Rectangle is { } rectangle)
        {
            maximum = Vector2.Min(maximum, new(rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height));
        }

        var silhouette = FillsBox(geometry.Contours, bounds) ? null : geometry.Contours;
        return new(silhouette, minimum, maximum, inverse, computed.EvenOdd, intersection);
    }

    /// <summary>Checks whether testing the box is equivalent to testing the outline.</summary>
    /// <param name="contours">The implicitly closed clip outline.</param>
    /// <param name="bounds">The outline's computed box.</param>
    /// <returns>True for a rectangle whose half-open edges equal the box edges.</returns>
    private static bool FillsBox(List<SvgContour>? contours, SvgViewBox bounds)
    {
        if (contours is not [{ Points: [var topLeft, var topRight, var bottomRight, var bottomLeft] }])
        {
            return false;
        }

        var left = bounds.X;
        var top = bounds.Y;
        var right = left + bounds.Width;
        var bottom = top + bounds.Height;
        return topLeft == new Vector2(left, top) && topRight == new Vector2(right, top)
            && bottomRight == new Vector2(right, bottom) && bottomLeft == new Vector2(left, bottom);
    }

    /// <summary>The viewport length references and local-to-device map of a clip.</summary>
    /// <param name="Viewport">The axes used by percentage lengths.</param>
    /// <param name="Transform">The affine transformation into device space.</param>
    private readonly record struct ClipSpace(SvgViewBox Viewport, Matrix3x2 Transform);
}
