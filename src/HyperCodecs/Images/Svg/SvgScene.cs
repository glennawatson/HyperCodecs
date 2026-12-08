// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>Paints a forward-only SVG stream in document order.</summary>
internal static class SvgScene
{
    /// <summary>The namespace for legacy SVG 1.1 references.</summary>
    private const string XLink = "http://www.w3.org/1999/xlink";

    /// <summary>Gets the fragment identifier, preferring the SVG 2 href over the legacy XLink value.</summary>
    /// <param name="element">The element that may contain a reference.</param>
    /// <returns>The local identifier without its prefix, or an empty span.</returns>
    internal static ReadOnlySpan<char> LocalReference(XmlReader element)
    {
        var href = Reference(element);
        return href.Length > 1 && href[0] == '#' ? href[1..] : [];
    }

    /// <summary>Reads the SVG 2 reference, falling back to the SVG 1.1 attribute.</summary>
    /// <param name="element">The element supplying the reference.</param>
    /// <returns>The reference without surrounding whitespace.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<char> Reference(XmlReader element) =>
        (element.GetAttribute("href") ?? element.GetAttribute("href", XLink)).AsSpan().Trim();

    /// <summary>Renders static geometry and same-document references in the requested pixel viewport.</summary>
    /// <param name="source">The original XML bytes, for replaying local references.</param>
    /// <param name="root">The forward reader positioned on the SVG root.</param>
    /// <param name="size">The destination viewport dimensions.</param>
    /// <param name="pixels">The caller-owned straight-alpha raster.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    internal static void Render(ReadOnlyMemory<byte> source, SvgXmlCursor root, ImageSize size, Span<byte> pixels, CancellationToken cancellationToken)
    {
        var surface = new SvgSurface(size, pixels, cancellationToken);
        var viewport = new SvgViewBox(0, 0, size.Width, size.Height);
        var frame = new SvgFrame(Matrix3x2.Identity, viewport, SvgStyle.Initial, null);
        Span<int> active = stackalloc int[SvgSceneContext.MaximumReferenceDepth];
        var sheet = SvgCssSheet.Read(source, cancellationToken, out var definitions);
        var context = new SvgSceneContext(source, active, sheet, definitions);
        if (sheet is not null)
        {
            root.TrackStyles();
        }

        pixels.Clear();
        var rootFrame = Enter(root, frame, sheet);
        DrawStyled(root, rootFrame, surface, ref context, viewport);
    }

    /// <summary>Applies the element's style and local transform before its enclosing transform.</summary>
    /// <param name="cursor">The element supplying local declarations, with its open ancestry.</param>
    /// <param name="parent">The surrounding user space and style.</param>
    /// <param name="sheet">The local CSS rules, if any.</param>
    /// <returns>The frame used to draw this element.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SvgFrame Enter(SvgXmlCursor cursor, in SvgFrame parent, SvgCssSheet? sheet) => Enter(cursor, parent, sheet, out _);

    /// <summary>Applies presentation and returns the local transform separately for a reusable instance.</summary>
    /// <param name="cursor">The element supplying local declarations, with its open ancestry.</param>
    /// <param name="parent">The surrounding user space and style.</param>
    /// <param name="sheet">The local CSS rules, if any.</param>
    /// <param name="local">The element transform before the parent's transform.</param>
    /// <returns>The frame used to draw this element.</returns>
    private static SvgFrame Enter(SvgXmlCursor cursor, in SvgFrame parent, SvgCssSheet? sheet, out Matrix3x2 local)
    {
        var element = cursor.Element;
        var style = parent.Style.Read(element, SvgGeometry.Diagonal(parent.Viewport), sheet, cursor.StylePath);
        local = SvgTransforms.Local(element);
        return parent with { Transform = local * parent.Transform, Style = style };
    }

    /// <summary>Draws one graphical element or a structural container.</summary>
    /// <param name="element">The graphic or container to draw.</param>
    /// <param name="parent">The enclosing frame.</param>
    /// <param name="surface">The destination pixels and cancellation token.</param>
    /// <param name="context">The current document references and limits.</param>
    private static void Draw(SvgXmlCursor element, in SvgFrame parent, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        surface.CancellationToken.ThrowIfCancellationRequested();
        if (!IsRenderable(element.Element.LocalName))
        {
            return;
        }

        context.Visit();
        DrawStyled(element, Enter(element, parent, context.Sheet), surface, ref context, null);
    }

    /// <summary>Tests whether an element can contribute directly to the static scene.</summary>
    /// <param name="name">The local SVG element name.</param>
    /// <returns>True for supported graphics, containers and use instances.</returns>
    private static bool IsRenderable(string name) => name is "g" or "a" or "svg" or "use" or "image" || SvgGeometry.IsShape(name);

    /// <summary>Composites element opacity once, after drawing its fill, stroke and descendants.</summary>
    /// <param name="element">The element and any descendants to compose.</param>
    /// <param name="frame">The frame after style inheritance.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="context">The limits and references for this draw.</param>
    /// <param name="viewport">A viewport supplied by the root or use instance, if any.</param>
    private static void DrawStyled(SvgXmlCursor element, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context, SvgViewBox? viewport)
    {
        if (!frame.Style.Display || frame.Style.Opacity == 0)
        {
            return;
        }

        if (frame.Style.Opacity >= 1)
        {
            DrawElement(element, frame, surface, ref context, viewport);
            return;
        }

        DrawIsolated(element, frame, surface, ref context, viewport);
    }

    /// <summary>Uses a temporary transparent layer so overlapping shapes share one opacity.</summary>
    /// <param name="element">The element that introduces opacity.</param>
    /// <param name="frame">The element's resolved presentation values.</param>
    /// <param name="surface">The backdrop receiving the layer.</param>
    /// <param name="context">The document state that owns the active layer budget.</param>
    /// <param name="viewport">The optional viewport supplied by an instance.</param>
    private static void DrawIsolated(SvgXmlCursor element, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context, SvgViewBox? viewport)
    {
        var length = surface.Pixels.Length;
        context.ReserveLayer(length);
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var layer = buffer.AsSpan(0, length);
            layer.Clear();
            var isolated = new SvgSurface(surface.Size, layer, surface.CancellationToken);
            DrawElement(element, frame with { Style = frame.Style with { Opacity = 1 } }, isolated, ref context, viewport);
            SvgRaster.CompositeLayer(surface, layer, frame.Style.Opacity);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            context.ReleaseLayer(length);
        }
    }

    /// <summary>Dispatches containers, references and paintable geometry.</summary>
    /// <param name="element">The element supplying geometry or child content.</param>
    /// <param name="frame">The transform and style for the element.</param>
    /// <param name="surface">The surface receiving the artwork.</param>
    /// <param name="context">The per-document render state.</param>
    /// <param name="viewport">The optional viewport supplied by the root or instance.</param>
    private static void DrawElement(SvgXmlCursor element, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context, SvgViewBox? viewport)
    {
        var tag = element.Element;
        switch (tag.LocalName)
        {
            case "g" or "a":
            {
                DrawChildren(element, frame, surface, ref context);
                break;
            }

            case "svg" or "symbol":
            {
                DrawViewport(element, viewport ?? NestedViewport(tag, frame.Viewport, new(float.NaN, float.NaN)), frame, surface, ref context);
                break;
            }

            case "use":
            {
                DrawReference(element, frame, surface, ref context);
                break;
            }

            case "image":
            {
                SvgEmbeddedImage.Draw(tag, frame, surface, ref context);
                break;
            }

            default:
            {
                if (frame.Style.Visible)
                {
                    var shape = ReadShape(tag, frame, surface.CancellationToken);
                    var clipped = SvgClipPaths.Apply(tag, frame, shape, ref context, surface.CancellationToken);
                    SvgRaster.Draw(shape, clipped, surface, ref context);
                }

                break;
            }
        }
    }

    /// <summary>Reads the local outline and any path-length calibration for its dash pattern.</summary>
    /// <param name="element">The geometry element.</param>
    /// <param name="frame">The viewport and presentation for this shape.</param>
    /// <param name="cancellationToken">Cancels parsing contours.</param>
    /// <returns>The outline to paint.</returns>
    private static SvgShape ReadShape(XmlReader element, in SvgFrame frame, CancellationToken cancellationToken)
    {
        var shape = SvgGeometry.Read(element, frame.Viewport, cancellationToken);
        return frame.Style.DashArray.Count == 0 ? shape : shape with { PathLength = SvgGeometry.AuthorPathLength(element) };
    }

    /// <summary>Paints the children in document order, preserving inherited user space.</summary>
    /// <param name="element">The container whose children are drawn.</param>
    /// <param name="frame">The user space inherited by the children.</param>
    /// <param name="surface">The destination surface.</param>
    /// <param name="context">The document reference and work limits.</param>
    private static void DrawChildren(SvgXmlCursor element, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        var tag = element.Element;
        if (tag.IsEmptyElement)
        {
            return;
        }

        var clipped = SvgClipPaths.Apply(tag, frame, default, ref context, surface.CancellationToken);
        var depth = tag.Depth;
        while (element.MoveToChild(depth))
        {
            Draw(element, clipped, surface, ref context);
        }
    }

    /// <summary>Resolves the bounds of a nested viewport.</summary>
    /// <param name="element">The element that introduces a new viewport.</param>
    /// <param name="parent">The enclosing viewport used for percentage lengths.</param>
    /// <param name="size">The width and height overrides, if supplied by use.</param>
    /// <returns>The viewport rectangle in the parent's user space.</returns>
    private static SvgViewBox NestedViewport(XmlReader element, SvgViewBox parent, SvgUseSize size) =>
        new(
            SvgGeometry.Length(element, "x", parent.Width, 0),
            SvgGeometry.Length(element, "y", parent.Height, 0),
            float.IsNaN(size.Width) ? SvgGeometry.Length(element, "width", parent.Width, parent.Width) : size.Width,
            float.IsNaN(size.Height) ? SvgGeometry.Length(element, "height", parent.Height, parent.Height) : size.Height);

    /// <summary>Applies the viewport clip before transforming the child coordinate system.</summary>
    /// <param name="element">The SVG or symbol element.</param>
    /// <param name="viewport">The viewport in the enclosing user space.</param>
    /// <param name="frame">The current frame before applying the viewport.</param>
    /// <param name="surface">The raster destination.</param>
    /// <param name="context">The render's document state.</param>
    private static void DrawViewport(SvgXmlCursor element, SvgViewBox viewport, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0)
        {
            return;
        }

        var tag = element.Element;
        var box = SvgViewBox.Read(tag.GetAttribute("viewBox"), viewport);
        if (box.Width == 0 || box.Height == 0 || !Matrix3x2.Invert(frame.Transform, out var inverse))
        {
            return;
        }

        // The output bitmap bounds the root; only nested viewports introduce a local clip.
        var clip = frame.Style.OverflowVisible || tag.Depth == 0 ? frame.Clip : new(viewport, inverse, null, frame.Clip);
        var map = box.Map(viewport, tag.GetAttribute("preserveAspectRatio"));
        var mapped = frame with { Transform = map * frame.Transform, Viewport = box, Clip = clip };
        DrawChildren(element, mapped, surface, ref context);
    }

    /// <summary>Resolves a local SVG 2 or SVG 1.1 use reference without accessing other documents.</summary>
    /// <param name="use">The use element.</param>
    /// <param name="frame">The frame inherited by the instance.</param>
    /// <param name="surface">The destination for the instance.</param>
    /// <param name="context">The document's references and active expansion chain.</param>
    private static void DrawReference(SvgXmlCursor use, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        var href = LocalReference(use.Element);
        if (href.IsEmpty)
        {
            return;
        }

        var token = surface.CancellationToken;
        if (context.Find(href, token) is not { } target
            || (use.Position >= target.Start && use.Position <= target.End)
            || !context.EnterReference(target.Start))
        {
            return;
        }

        try
        {
            if (context.TryGetRectangle(target.Start, frame, out var rectangle))
            {
                var inherited = PositionUse(use.Element, frame, surface, ref context);
                rectangle.Draw(inherited, surface, ref context);
                return;
            }

            using var reference = context.OpenReference(target, token);
            if (context.Sheet is not null)
            {
                reference.TrackStyles();
            }

            DrawInstance(use.Element, reference, target, frame, surface, ref context);
        }
        finally
        {
            context.LeaveReference();
        }
    }

    /// <summary>Applies the translation and clipping introduced by a use element.</summary>
    /// <param name="use">The use element supplying geometry overrides.</param>
    /// <param name="frame">The original use frame.</param>
    /// <param name="surface">The output surface and cancellation token.</param>
    /// <param name="context">The document render state.</param>
    /// <returns>The frame inherited by the shadow tree root.</returns>
    private static SvgFrame PositionUse(XmlReader use, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        var x = SvgGeometry.Length(use, "x", frame.Viewport.Width, 0);
        var y = SvgGeometry.Length(use, "y", frame.Viewport.Height, 0);
        var translated = frame with { Transform = Matrix3x2.CreateTranslation(x, y) * frame.Transform };
        return SvgClipPaths.Apply(use, translated, default, ref context, surface.CancellationToken);
    }

    /// <summary>Applies the use element's translation and optional viewport dimensions.</summary>
    /// <param name="use">The use element supplying geometry overrides.</param>
    /// <param name="target">The referenced source element.</param>
    /// <param name="definition">The target's indexed source range.</param>
    /// <param name="frame">The original use frame.</param>
    /// <param name="surface">The output surface.</param>
    /// <param name="context">The document render state.</param>
    private static void DrawInstance(XmlReader use, SvgXmlCursor target, SvgDefinition definition, in SvgFrame frame, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        var viewport = frame.Viewport;
        var clipped = PositionUse(use, frame, surface, ref context);
        if (target.Element.LocalName is not ("svg" or "symbol"))
        {
            if (context.ShouldPrepareRectangle(definition))
            {
                PrepareRectangle(target, clipped, surface, ref context);
            }
            else
            {
                Draw(target, clipped, surface, ref context);
            }

            return;
        }

        var size = new SvgUseSize(SvgGeometry.Length(use, "width", viewport.Width, float.NaN), SvgGeometry.Length(use, "height", viewport.Height, float.NaN));
        var instance = Enter(target, clipped, context.Sheet);
        DrawStyled(target, instance, surface, ref context, NestedViewport(target.Element, viewport, size));
    }

    /// <summary>Draws a rectangle or single-child group and saves a recipe when possible.</summary>
    /// <param name="target">The cursor at the source element's start tag.</param>
    /// <param name="parent">The frame inherited from the use element.</param>
    /// <param name="surface">The output surface and cancellation token.</param>
    /// <param name="context">The document's render state and rectangle cache.</param>
    private static void PrepareRectangle(SvgXmlCursor target, in SvgFrame parent, SvgSurface surface, scoped ref SvgSceneContext context)
    {
        var template = new RectanglePreparation(target.Position, parent.Style, null);
        if (target.Element.LocalName == "rect")
        {
            DrawPreparedRectangle(target, parent, template, surface, ref context);
            return;
        }

        surface.CancellationToken.ThrowIfCancellationRequested();
        context.Visit();
        var group = Enter(target, parent, context.Sheet, out var local);
        if (!CanPrepareRectangle(target.Element, group.Style))
        {
            DrawStyled(target, group, surface, ref context, null);
            return;
        }

        if (target.MoveToChild(target.Element.Depth))
        {
            DrawRectangleChild(target, group, template with { Group = local }, surface, ref context);
        }
    }

    /// <summary>Draws the single child of a candidate group using the ordinary renderer for other graphics.</summary>
    /// <param name="target">The cursor at the child element's start tag.</param>
    /// <param name="parent">The frame inherited from its group.</param>
    /// <param name="template">The source reference and its inputs.</param>
    /// <param name="surface">The output surface and cancellation token.</param>
    /// <param name="context">The document render state.</param>
    private static void DrawRectangleChild(
        SvgXmlCursor target,
        in SvgFrame parent,
        in RectanglePreparation template,
        SvgSurface surface,
        scoped ref SvgSceneContext context)
    {
        if (target.Element.LocalName == "rect")
        {
            DrawPreparedRectangle(target, parent, template, surface, ref context);
            return;
        }

        Draw(target, parent, surface, ref context);
    }

    /// <summary>Shares the ordinary rectangle draw path while retaining eligible analytical geometry.</summary>
    /// <param name="target">The cursor at the rectangle's source start tag.</param>
    /// <param name="parent">The frame inherited from use or its group.</param>
    /// <param name="template">The source reference and its inputs.</param>
    /// <param name="surface">The output surface and cancellation token.</param>
    /// <param name="context">The document's render state and rectangle cache.</param>
    private static void DrawPreparedRectangle(
        SvgXmlCursor target,
        in SvgFrame parent,
        in RectanglePreparation template,
        SvgSurface surface,
        scoped ref SvgSceneContext context)
    {
        surface.CancellationToken.ThrowIfCancellationRequested();
        context.Visit();
        var frame = Enter(target, parent, context.Sheet, out var local);
        var element = target.Element;
        if (!frame.Style.Visible || !CanPrepareRectangle(element, frame.Style))
        {
            DrawStyled(target, frame, surface, ref context, null);
            return;
        }

        var shape = ReadShape(element, frame, surface.CancellationToken);
        if (shape.Rectangle is { } box)
        {
            context.SaveRectangle(template.Start, new(frame.Viewport, template.InheritedStyle, frame.Style, box, shape.PathLength, local, template.Group));
        }

        SvgRaster.Draw(shape, frame, surface, ref context);
    }

    /// <summary>Checks for properties that require normal isolated painting or clip resolution.</summary>
    /// <param name="element">The current shape or group.</param>
    /// <param name="style">The element's computed style.</param>
    /// <returns>True for a displayed, fully opaque element without a local clip.</returns>
    private static bool CanPrepareRectangle(XmlReader element, in SvgStyle style) =>
        style.Display && style.Opacity >= 1 && SvgGeometry.Presentation(element, "clip-path").IsEmpty;

    /// <summary>The reference inputs shared when preparing a direct or grouped rectangle.</summary>
    /// <param name="Start">The source position of the target root.</param>
    /// <param name="InheritedStyle">The presentation state of the use element.</param>
    /// <param name="Group">The local transform of the optional group.</param>
    private readonly record struct RectanglePreparation(int Start, SvgStyle InheritedStyle, Matrix3x2? Group);

    /// <summary>The width and height overrides from a referencing use element.</summary>
    /// <param name="Width">The instance width, or NaN when unspecified.</param>
    /// <param name="Height">The instance height, or NaN when unspecified.</param>
    private readonly record struct SvgUseSize(float Width, float Height);
}
