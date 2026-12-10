// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>The inherited and local presentation values needed to paint SVG geometry.</summary>
/// <param name="Fill">The paint covering the interior.</param>
/// <param name="Stroke">The paint covering the contour.</param>
/// <param name="Color">The value supplied by currentColor.</param>
/// <param name="StrokeWidth">The width of the stroke in user coordinates.</param>
/// <param name="StrokeOpacity">The opacity applied to the stroke.</param>
/// <param name="FillOpacity">The opacity applied to the fill.</param>
/// <param name="Opacity">The opacity applied after composing this graphic and its descendants.</param>
/// <param name="EvenOdd">Whether to fill using the even-odd instead of nonzero rule.</param>
/// <param name="Display">Whether this element participates in the scene.</param>
/// <param name="Visible">Whether this graphic paints.</param>
/// <param name="OverflowVisible">Whether a nested viewport allows content outside its bounds.</param>
/// <param name="LineCap">The shape of each open stroke endpoint.</param>
/// <param name="LineJoin">The geometry joining consecutive stroke segments.</param>
/// <param name="MiterLimit">The largest permitted ratio at a miter join.</param>
/// <param name="DashArray">The validated dash and gap lengths.</param>
/// <param name="DashOffset">The distance into the pattern at the start of each subpath.</param>
internal readonly record struct SvgStyle(
    SvgPaint Fill,
    SvgPaint Stroke,
    SvgColor Color,
    float StrokeWidth,
    float StrokeOpacity,
    float FillOpacity,
    float Opacity,
    bool EvenOdd,
    bool Display,
    bool Visible,
    bool OverflowVisible,
    SvgLineCap LineCap,
    SvgLineJoin LineJoin,
    float MiterLimit,
    SvgDashArray DashArray,
    SvgDashLength DashOffset)
{
    /// <summary>The largest default miter ratio before a join becomes bevelled.</summary>
    private const float InitialMiterLimit = 4;

    /// <summary>The visibility and overflow keyword that permits painting.</summary>
    private const string VisibleKeyword = "visible";

    /// <summary>The opacity property name.</summary>
    private const string OpacityName = "opacity";

    /// <summary>The start of the stroke property names.</summary>
    private const string StrokePrefix = "stroke-";

    /// <summary>The start of the fill property names.</summary>
    private const string FillPrefix = "fill-";

    /// <summary>The presentation properties consumed by the renderer's style state.</summary>
    internal enum Property
    {
        /// <summary>An attribute or declaration not used by this style.</summary>
        Other = 0,

        /// <summary>The interior paint.</summary>
        Fill = 1,

        /// <summary>The outline paint.</summary>
        Stroke = 2,

        /// <summary>The value of currentColor.</summary>
        Color = 3,

        /// <summary>The outline thickness.</summary>
        StrokeWidth = 4,

        /// <summary>The outline opacity.</summary>
        StrokeOpacity = 5,

        /// <summary>The interior opacity.</summary>
        FillOpacity = 6,

        /// <summary>The composed element opacity.</summary>
        Opacity = 7,

        /// <summary>The interior winding rule.</summary>
        FillRule = 8,

        /// <summary>Whether the element participates in the scene.</summary>
        Display = 9,

        /// <summary>Whether the element paints.</summary>
        Visibility = 10,

        /// <summary>Whether content may paint beyond a nested viewport.</summary>
        Overflow = 11,

        /// <summary>The stroke endpoint shape.</summary>
        LineCap = 12,

        /// <summary>The shape of a stroke join.</summary>
        LineJoin = 13,

        /// <summary>The limit for pointed stroke joins.</summary>
        MiterLimit = 14,

        /// <summary>The repeating lengths of painted and unpainted spans.</summary>
        DashArray = 15,

        /// <summary>The initial position in the repeating pattern.</summary>
        DashOffset = 16,
    }

    /// <summary>Gets the SVG initial values before any inheritance.</summary>
    internal static SvgStyle Initial =>
        new(
            new(new(0, 0, 0, byte.MaxValue), false, default),
            default,
            new(0, 0, 0, byte.MaxValue),
            1,
            1,
            1,
            1,
            false,
            true,
            true,
            false,
            SvgLineCap.Butt,
            SvgLineJoin.Miter,
            InitialMiterLimit,
            default,
            default);

    /// <summary>Identifies style properties before reading their values from XML.</summary>
    /// <param name="name">The attribute or CSS property name.</param>
    /// <returns>The presentation property handled here, or Other.</returns>
    internal static Property FindProperty(ReadOnlySpan<char> name)
    {
        if (name.StartsWith(StrokePrefix))
        {
            return FindStrokeProperty(name[StrokePrefix.Length..]);
        }

        if (name.StartsWith(FillPrefix))
        {
            return FindFillProperty(name[FillPrefix.Length..]);
        }

        if (name.SequenceEqual("fill"))
        {
            return Property.Fill;
        }

        if (name.SequenceEqual("stroke"))
        {
            return Property.Stroke;
        }

        if (name.SequenceEqual("color"))
        {
            return Property.Color;
        }

        if (name.SequenceEqual(OpacityName))
        {
            return Property.Opacity;
        }

        if (name.SequenceEqual("display"))
        {
            return Property.Display;
        }

        if (name.SequenceEqual("visibility"))
        {
            return Property.Visibility;
        }

        return name.SequenceEqual("overflow") ? Property.Overflow : Property.Other;
    }

    /// <summary>Identifies the properties whose names start with stroke and a hyphen.</summary>
    /// <param name="name">The name after the prefix.</param>
    /// <returns>The stroke property, or Other.</returns>
    internal static Property FindStrokeProperty(ReadOnlySpan<char> name)
    {
        if (name.SequenceEqual("width"))
        {
            return Property.StrokeWidth;
        }

        if (name.SequenceEqual(OpacityName))
        {
            return Property.StrokeOpacity;
        }

        if (name.SequenceEqual("linecap"))
        {
            return Property.LineCap;
        }

        if (name.SequenceEqual("linejoin"))
        {
            return Property.LineJoin;
        }

        if (name.SequenceEqual("miterlimit"))
        {
            return Property.MiterLimit;
        }

        if (name.SequenceEqual("dasharray"))
        {
            return Property.DashArray;
        }

        return name.SequenceEqual("dashoffset") ? Property.DashOffset : Property.Other;
    }

    /// <summary>Identifies the properties whose names start with fill and a hyphen.</summary>
    /// <param name="name">The name after the prefix.</param>
    /// <returns>The fill property, or Other.</returns>
    internal static Property FindFillProperty(ReadOnlySpan<char> name)
    {
        if (name.SequenceEqual(OpacityName))
        {
            return Property.FillOpacity;
        }

        return name.SequenceEqual("rule") ? Property.FillRule : Property.Other;
    }

    /// <summary>Excludes invalid or unsupported paint values before they can win the cascade.</summary>
    /// <param name="property">The presentation property.</param>
    /// <param name="value">The trimmed CSS value.</param>
    /// <returns>True when the renderer supports the declaration.</returns>
    internal static bool IsSupportedCssValue(Property property, ReadOnlyMemory<char> value) =>
        value.Span is "inherit" or "initial" or "unset" || IsSupportedPropertyValue(property, value);

    /// <summary>Inherits paint values and applies presentation attributes, stylesheets and inline CSS.</summary>
    /// <param name="element">The element supplying local declarations, with its open ancestry.</param>
    /// <param name="diagonal">The normalized viewport diagonal for percentage stroke widths.</param>
    /// <param name="sheet">The local stylesheet rules, when present.</param>
    /// <returns>The presentation values for this element.</returns>
    internal SvgStyle Read(SvgXmlCursor element, float diagonal, SvgCssSheet? sheet)
    {
        var computed = this with { Opacity = 1, Display = true, OverflowVisible = false };
        var kept = element.Kept;
        while (element.MoveToNextAttribute())
        {
            var property = FindProperty(element.LocalName);
            if (property != Property.Other && element.NamespaceUri.Length == 0)
            {
                computed = computed.Apply(property, element.Value(), diagonal, this, kept);
            }
        }

        element.MoveToElement();
        var declarations = element.InlineStyle;
        return declarations.IsEmpty && sheet is null ? computed : ApplyCss(computed, declarations, sheet, element.StylePath, diagonal, kept);
    }

    /// <summary>Checks the portion of each property's grammar supported by the renderer.</summary>
    /// <param name="property">The presentation property.</param>
    /// <param name="value">The trimmed CSS value.</param>
    /// <returns>Whether the value can be applied.</returns>
    private static bool IsSupportedPropertyValue(Property property, ReadOnlyMemory<char> value) => property switch
    {
        Property.Fill or Property.Stroke => SvgPaint.IsSupportedCssValue(value.Span),
        Property.Color => value.Span.Equals("currentColor", StringComparison.OrdinalIgnoreCase) || SvgColor.TryRead(value.Span, out _),
        Property.StrokeWidth => SvgLengths.Read(value.Span, 1, float.NaN) >= 0,
        Property.MiterLimit => SvgLengths.Read(value.Span, 1, float.NaN) >= 1,
        Property.StrokeOpacity or Property.FillOpacity or Property.Opacity => float.IsFinite(SvgLengths.Read(value.Span, 1, float.NaN)),
        Property.DashOffset => SvgDashLength.TryRead(value.Span, out _),
        Property.DashArray => value.Span.SequenceEqual("none") || SvgDashArray.Read(value, default).Count != 0,
        _ => IsKeyword(property, value.Span),
    };

    /// <summary>Validates the keyword-only presentation values.</summary>
    /// <param name="property">The presentation property.</param>
    /// <param name="value">The CSS keyword.</param>
    /// <returns>True when the renderer has behavior for the keyword.</returns>
    private static bool IsKeyword(Property property, ReadOnlySpan<char> value)
    {
        var names = KeywordList(property);
        foreach (var range in names.Split('|'))
        {
            if (value.SequenceEqual(names[range]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the supported CSS keyword spellings for a presentation property.</summary>
    /// <param name="property">The property being parsed.</param>
    /// <returns>The supported spellings separated by vertical bars.</returns>
    private static ReadOnlySpan<char> KeywordList(Property property) => property switch
    {
        Property.FillRule => "nonzero|evenodd",
        Property.Visibility => $"{VisibleKeyword}|hidden|collapse",
        Property.Overflow => $"{VisibleKeyword}|hidden|clip|auto|scroll",
        Property.LineCap => "butt|round|square",
        Property.LineJoin => "miter|round|bevel",
        Property.Display => "none|inline|block|inline-block|list-item|table|flex|grid|contents|inline-flex|inline-grid|inline-table|table-row|table-cell|"
            + "table-row-group|table-header-group|table-footer-group|table-column|table-column-group|table-caption|flow-root|run-in",
        _ => [],
    };

    /// <summary>Resolves the SVG stroke cap keywords.</summary>
    /// <param name="value">The value of stroke-linecap.</param>
    /// <returns>The cap geometry.</returns>
    private static SvgLineCap ReadLineCap(ReadOnlySpan<char> value) => value switch
    {
        "round" => SvgLineCap.Round,
        "square" => SvgLineCap.Square,
        _ => SvgLineCap.Butt,
    };

    /// <summary>Resolves the SVG stroke join keywords.</summary>
    /// <param name="value">The value of stroke-linejoin.</param>
    /// <returns>The join geometry.</returns>
    private static SvgLineJoin ReadLineJoin(ReadOnlySpan<char> value) => value switch
    {
        "round" => SvgLineJoin.Round,
        "bevel" => SvgLineJoin.Bevel,
        _ => SvgLineJoin.Miter,
    };

    /// <summary>Clamps numeric and percentage opacity to a unit interval.</summary>
    /// <param name="value">The optional opacity declaration.</param>
    /// <param name="fallback">The opacity used for unsupported values.</param>
    /// <returns>The opacity from zero to one.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ReadOpacity(ReadOnlySpan<char> value, float fallback) =>
        Math.Clamp(SvgLengths.Read(value, 1, fallback), 0, 1);

    /// <summary>Moves a paint server reference into the render's store, since the style outlives the attribute it came from.</summary>
    /// <param name="paint">The parsed paint.</param>
    /// <param name="kept">The render's store.</param>
    /// <returns>The paint, with any reference held by the store.</returns>
    private static SvgPaint Keep(SvgPaint paint, SvgTextBlocks kept) =>
        paint.Reference.IsEmpty ? paint : paint with { Reference = kept.Keep(paint.Reference) };

    /// <summary>Moves a dash pattern's text into the render's store, since the style outlives the attribute it came from.</summary>
    /// <param name="dashes">The parsed pattern.</param>
    /// <param name="kept">The render's store.</param>
    /// <returns>The pattern, with its text held by the store.</returns>
    private static SvgDashArray Keep(SvgDashArray dashes, SvgTextBlocks kept) => dashes with { Source = kept.Keep(dashes.Source) };

    /// <summary>Applies the winning CSS declarations to the style built from presentation attributes.</summary>
    /// <param name="computed">The style with inheritance and presentation attributes applied.</param>
    /// <param name="inline">The style attribute text.</param>
    /// <param name="sheet">The compiled author stylesheet.</param>
    /// <param name="path">The ancestry to match at this element.</param>
    /// <param name="diagonal">The viewport diagonal for percentage stroke widths.</param>
    /// <param name="kept">The render's store for text the style keeps.</param>
    /// <returns>The final presentation style.</returns>
    private SvgStyle ApplyCss(SvgStyle computed, ReadOnlyMemory<char> inline, SvgCssSheet? sheet, ReadOnlySpan<SvgCssElement> path, float diagonal, SvgTextBlocks kept)
    {
        SvgCssCascade cascade = default;
        sheet?.Match(path, ref cascade);
        cascade.AddInline(inline);
        for (var index = 1; index < SvgCssCascade.Count; index++)
        {
            var property = (Property)index;
            var value = cascade.Value(property);
            if (!value.IsEmpty)
            {
                computed = computed.Apply(property, value, diagonal, this, kept);
            }
        }

        return computed;
    }

    /// <summary>Applies one recognized presentation value.</summary>
    /// <param name="property">The presentation property.</param>
    /// <param name="value">The property value, which may be valid only until the cursor moves.</param>
    /// <param name="diagonal">The normalized viewport diagonal.</param>
    /// <param name="inherited">The parent presentation style before local declarations began.</param>
    /// <param name="kept">The render's store for text the style keeps.</param>
    /// <returns>The changed style, or this style for an unsupported property.</returns>
    private SvgStyle Apply(Property property, ReadOnlyMemory<char> value, float diagonal, in SvgStyle inherited, SvgTextBlocks kept)
    {
        value = value.Trim();
        if (value.Span.SequenceEqual("inherit") || (property == Property.Color && value.Span.Equals("currentColor", StringComparison.OrdinalIgnoreCase)))
        {
            return Copy(property, inherited);
        }

        return value.Span switch
        {
            "initial" => Copy(property, Initial),
            "unset" => Copy(property, property is Property.Display or Property.Opacity or Property.Overflow ? Initial : inherited),
            _ => ApplyValue(property, value, diagonal, kept),
        };
    }

    /// <summary>Copies one explicit inherited or initial value into the local style.</summary>
    /// <param name="property">The property to replace.</param>
    /// <param name="origin">The selected source style.</param>
    /// <returns>The changed local style.</returns>
    private SvgStyle Copy(Property property, in SvgStyle origin) => property switch
    {
        Property.Fill => this with { Fill = origin.Fill },
        Property.Stroke => this with { Stroke = origin.Stroke },
        Property.Color => this with { Color = origin.Color },
        Property.StrokeWidth => this with { StrokeWidth = origin.StrokeWidth },
        Property.StrokeOpacity => this with { StrokeOpacity = origin.StrokeOpacity },
        Property.FillOpacity => this with { FillOpacity = origin.FillOpacity },
        Property.Opacity => this with { Opacity = origin.Opacity },
        Property.FillRule => this with { EvenOdd = origin.EvenOdd },
        Property.Display => this with { Display = origin.Display },
        Property.Visibility => this with { Visible = origin.Visible },
        Property.Overflow => this with { OverflowVisible = origin.OverflowVisible },
        Property.LineCap => this with { LineCap = origin.LineCap },
        Property.LineJoin => this with { LineJoin = origin.LineJoin },
        Property.MiterLimit => this with { MiterLimit = origin.MiterLimit },
        Property.DashArray => this with { DashArray = origin.DashArray },
        _ => this with { DashOffset = origin.DashOffset },
    };

    /// <summary>Dispatches a recognized property to its value parser.</summary>
    /// <param name="property">The presentation property.</param>
    /// <param name="value">The trimmed declaration value.</param>
    /// <param name="diagonal">The normalized viewport diagonal.</param>
    /// <param name="kept">The render's store for paint references and dash patterns, the only text a style keeps.</param>
    /// <returns>The style after applying the declaration.</returns>
    private SvgStyle ApplyValue(Property property, ReadOnlyMemory<char> value, float diagonal, SvgTextBlocks kept) => property switch
    {
        Property.Fill => this with { Fill = Keep(SvgPaint.Read(value, Fill), kept) },
        Property.Stroke => this with { Stroke = Keep(SvgPaint.Read(value, Stroke), kept) },
        Property.Color => this with { Color = SvgPaint.Read(value, new(Color, false, default)).Resolve(Color) },
        Property.StrokeWidth => this with { StrokeWidth = MathF.Max(0, SvgLengths.Read(value.Span, diagonal, StrokeWidth)) },
        Property.StrokeOpacity => this with { StrokeOpacity = ReadOpacity(value.Span, StrokeOpacity) },
        Property.FillOpacity => this with { FillOpacity = ReadOpacity(value.Span, FillOpacity) },
        Property.Opacity => this with { Opacity = ReadOpacity(value.Span, Opacity) },
        Property.FillRule => this with { EvenOdd = value.Span.SequenceEqual("evenodd") },
        Property.Display => this with { Display = !value.Span.SequenceEqual("none") },
        Property.Visibility => this with { Visible = value.Span.SequenceEqual(VisibleKeyword) },
        Property.Overflow => this with { OverflowVisible = value.Span.SequenceEqual(VisibleKeyword) },
        Property.LineCap => this with { LineCap = ReadLineCap(value.Span) },
        Property.LineJoin => this with { LineJoin = ReadLineJoin(value.Span) },
        Property.MiterLimit => this with { MiterLimit = MathF.Max(1, SvgLengths.Read(value.Span, 1, MiterLimit)) },
        Property.DashArray => this with { DashArray = Keep(SvgDashArray.Read(value, DashArray), kept) },
        _ => this with { DashOffset = SvgDashLength.Read(value.Span, DashOffset) },
    };
}
