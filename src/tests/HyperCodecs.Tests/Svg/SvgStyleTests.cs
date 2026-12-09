// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Xml;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks how presentation values are read, inherited and validated.</summary>
public sealed class SvgStyleTests
{
    /// <summary>The name of the property kind for unrecognised names.</summary>
    private const string Unknown = "Other";

    /// <summary>The viewport diagonal used for percentage widths.</summary>
    private const float Diagonal = 100;

    /// <summary>The element that gives every property a value that differs from its initial value.</summary>
    private const string ParentElement =
        "<g fill=\"blue\" stroke=\"red\" color=\"green\" stroke-width=\"5\" stroke-opacity=\"0.5\" fill-opacity=\"0.25\" opacity=\"0.75\" "
        + "fill-rule=\"evenodd\" display=\"none\" visibility=\"hidden\" overflow=\"visible\" stroke-linecap=\"round\" stroke-linejoin=\"bevel\" "
        + "stroke-miterlimit=\"3\" stroke-dasharray=\"2 1\" stroke-dashoffset=\"1\"/>";

    /// <summary>Names the property for each supported attribute and CSS name.</summary>
    /// <param name="name">The attribute or CSS property name.</param>
    /// <param name="expected">The name of the property.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("fill", "Fill")]
    [Arguments("stroke", "Stroke")]
    [Arguments("color", "Color")]
    [Arguments("stroke-width", "StrokeWidth")]
    [Arguments("stroke-opacity", "StrokeOpacity")]
    [Arguments("fill-opacity", "FillOpacity")]
    [Arguments("opacity", "Opacity")]
    [Arguments("fill-rule", "FillRule")]
    [Arguments("display", "Display")]
    [Arguments("visibility", "Visibility")]
    [Arguments("overflow", "Overflow")]
    [Arguments("stroke-linecap", "LineCap")]
    [Arguments("stroke-linejoin", "LineJoin")]
    [Arguments("stroke-miterlimit", "MiterLimit")]
    [Arguments("stroke-dasharray", "DashArray")]
    [Arguments("stroke-dashoffset", "DashOffset")]
    [Arguments("font-size", "Other")]
    [Arguments("colox", "Other")]
    [Arguments("fils", "Other")]
    [Arguments("strokx", "Other")]
    [Arguments("opacitx", "Other")]
    [Arguments("displax", "Other")]
    [Arguments("overflox", "Other")]
    [Arguments("visibilitx", "Other")]
    [Arguments("fill-rulx", "Other")]
    [Arguments("stroke-widtx", "Other")]
    [Arguments("fill-opacitx", "Other")]
    [Arguments("stroke-opacitx", "Other")]
    [Arguments("stroke-linecax", "Other")]
    [Arguments("stroke-linejoix", "Other")]
    [Arguments("stroke-miterlimix", "Other")]
    [Arguments("stroke-dasharrax", "Other")]
    [Arguments("stroke-dashoffsex", "Other")]
    [Arguments("", "Other")]
    public async Task FindProperty_Name_ReturnsTheProperty(string name, string expected) =>
        await Assert.That(SvgStyle.FindProperty(name).ToString()).IsEqualTo(expected);

    /// <summary>Treats every name one character away from a property name as unknown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindProperty_NearMisses_ReturnOther()
    {
        string[] names =
        [
            "fill", "stroke", "color", "stroke-width", "stroke-opacity", "fill-opacity", "opacity", "fill-rule", "display", "visibility",
            "overflow", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset",
        ];
        var recognised = 0;
        foreach (var name in names)
        {
            for (var position = 0; position < name.Length; position++)
            {
                var miss = string.Concat(name.AsSpan(0, position), "x", name.AsSpan(position + 1));
                recognised += SvgStyle.FindProperty(miss).ToString() == Unknown ? 0 : 1;
            }

            recognised += SvgStyle.FindProperty($"{name}x").ToString() == Unknown ? 0 : 1;
            recognised += SvgStyle.FindProperty(name[..^1]).ToString() == Unknown ? 0 : 1;
        }

        await Assert.That(recognised).IsEqualTo(0);
    }

    /// <summary>Accepts the values the renderer can apply and refuses the others.</summary>
    /// <param name="property">The property name.</param>
    /// <param name="value">The value text.</param>
    /// <param name="expected">Whether the value is supported.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Fill", "red", true)]
    [Arguments("Fill", "url(#a)", true)]
    [Arguments("Fill", "bogus", false)]
    [Arguments("Stroke", "none", true)]
    [Arguments("Color", "currentColor", true)]
    [Arguments("Color", "CURRENTCOLOR", true)]
    [Arguments("Color", "red", true)]
    [Arguments("Color", "bogus", false)]
    [Arguments("StrokeWidth", "2", true)]
    [Arguments("StrokeWidth", "-2", false)]
    [Arguments("MiterLimit", "1", true)]
    [Arguments("MiterLimit", "0.5", false)]
    [Arguments("StrokeOpacity", "0.5", true)]
    [Arguments("FillOpacity", "bogus", false)]
    [Arguments("Opacity", "50%", true)]
    [Arguments("DashOffset", "3", true)]
    [Arguments("DashOffset", "bogus", false)]
    [Arguments("DashArray", "none", true)]
    [Arguments("DashArray", "2 1", true)]
    [Arguments("DashArray", "bogus", false)]
    [Arguments("FillRule", "evenodd", true)]
    [Arguments("FillRule", "nonzero", true)]
    [Arguments("FillRule", "bogus", false)]
    [Arguments("Visibility", "collapse", true)]
    [Arguments("Visibility", "bogus", false)]
    [Arguments("Overflow", "scroll", true)]
    [Arguments("Overflow", "bogus", false)]
    [Arguments("LineCap", "square", true)]
    [Arguments("LineCap", "bogus", false)]
    [Arguments("LineJoin", "bevel", true)]
    [Arguments("LineJoin", "bogus", false)]
    [Arguments("Display", "table-caption", true)]
    [Arguments("Display", "bogus", false)]
    [Arguments("Other", "x", false)]
    [Arguments("Fill", "inherit", true)]
    [Arguments("Display", "initial", true)]
    [Arguments("Overflow", "unset", true)]
    public async Task IsSupportedCssValue_Value_ChecksTheGrammar(string property, string value, bool expected) =>
        await Assert.That(SvgStyle.IsSupportedCssValue(Enum.Parse<SvgStyle.Property>(property), value.AsMemory())).IsEqualTo(expected);

    /// <summary>Copies the inherited or initial value for each property when a keyword asks for it.</summary>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="keyword">The keyword.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task Read_Keyword_CopiesTheChosenValue(
        [Matrix(
            "fill",
            "stroke",
            "color",
            "stroke-width",
            "stroke-opacity",
            "fill-opacity",
            "opacity",
            "fill-rule",
            "display",
            "visibility",
            "overflow",
            "stroke-linecap",
            "stroke-linejoin",
            "stroke-miterlimit",
            "stroke-dasharray",
            "stroke-dashoffset")] string attribute,
        [Matrix("inherit", "initial", "unset")] string keyword)
    {
        var parent = await ReadStyle(SvgStyle.Initial, ParentElement);

        var child = await ReadStyle(parent, $"<rect {attribute}=\"{keyword}\"/>");

        var source = keyword == "inherit" || (keyword == "unset" && attribute is not ("display" or "opacity" or "overflow")) ? parent : SvgStyle.Initial;
        await Assert.That(Describe(child, attribute)).IsEqualTo(Describe(source, attribute));
    }

    /// <summary>Takes the current color from the parent when a color property says currentColor.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ColorCurrentColor_InheritsTheParentColor()
    {
        var parent = await ReadStyle(SvgStyle.Initial, ParentElement);

        var child = await ReadStyle(parent, "<rect color=\"currentColor\"/>");

        await Assert.That(child.Color).IsEqualTo(parent.Color);
    }

    /// <summary>Reads each property value and keeps the inherited value when the text is bad.</summary>
    /// <param name="attribute">The attribute name.</param>
    /// <param name="value">The value text.</param>
    /// <param name="expected">The expected description of the field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("stroke-opacity", "2", "1")]
    [Arguments("stroke-opacity", "-1", "0")]
    [Arguments("stroke-opacity", "bogus", "0.5")]
    [Arguments("fill-opacity", "0.5", "0.5")]
    [Arguments("opacity", "0.5", "0.5")]
    [Arguments("stroke-width", "-3", "0")]
    [Arguments("stroke-width", "50%", "50")]
    [Arguments("fill-rule", "evenodd", "True")]
    [Arguments("fill-rule", "nonzero", "False")]
    [Arguments("display", "none", "False")]
    [Arguments("display", "inline", "True")]
    [Arguments("visibility", "visible", "True")]
    [Arguments("visibility", "collapse", "False")]
    [Arguments("overflow", "visible", "True")]
    [Arguments("overflow", "hidden", "False")]
    [Arguments("stroke-linecap", "round", "Round")]
    [Arguments("stroke-linecap", "square", "Square")]
    [Arguments("stroke-linecap", "butt", "Butt")]
    [Arguments("stroke-linejoin", "round", "Round")]
    [Arguments("stroke-linejoin", "bevel", "Bevel")]
    [Arguments("stroke-linejoin", "miter", "Miter")]
    [Arguments("stroke-miterlimit", "0.5", "1")]
    [Arguments("stroke-miterlimit", "7", "7")]
    [Arguments("stroke-dashoffset", "4", "4|False")]
    public async Task Read_Value_AppliesTheValue(string attribute, string value, string expected)
    {
        var parent = await ReadStyle(SvgStyle.Initial, ParentElement);

        var child = await ReadStyle(parent, $"<rect {attribute}=\"{value}\"/>");

        await Assert.That(Describe(child, attribute)).IsEqualTo(expected);
    }

    /// <summary>Reads the presentation attributes of one element.</summary>
    /// <param name="parent">The inherited style.</param>
    /// <param name="element">The element markup.</param>
    /// <returns>The computed style.</returns>
    private static async Task<SvgStyle> ReadStyle(SvgStyle parent, string element)
    {
        using var reader = XmlReader.Create(new StringReader(element), new() { Async = true });
        _ = await reader.MoveToContentAsync();
        return parent.Read(reader, Diagonal, null, []);
    }

    /// <summary>Describes the field that an attribute controls.</summary>
    /// <param name="style">The style.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <returns>The field as text.</returns>
    private static string Describe(in SvgStyle style, string attribute) => attribute switch
    {
        "fill" => $"{style.Fill.Color}|{style.Fill.Current}|{style.Fill.Reference}",
        "stroke" => $"{style.Stroke.Color}|{style.Stroke.Current}|{style.Stroke.Reference}",
        "color" => style.Color.ToString(),
        "stroke-width" => style.StrokeWidth.ToString(CultureInfo.InvariantCulture),
        "stroke-opacity" => style.StrokeOpacity.ToString(CultureInfo.InvariantCulture),
        "fill-opacity" => style.FillOpacity.ToString(CultureInfo.InvariantCulture),
        "opacity" => style.Opacity.ToString(CultureInfo.InvariantCulture),
        "fill-rule" => style.EvenOdd.ToString(),
        "display" => style.Display.ToString(),
        "visibility" => style.Visible.ToString(),
        "overflow" => style.OverflowVisible.ToString(),
        "stroke-linecap" => style.LineCap.ToString(),
        "stroke-linejoin" => style.LineJoin.ToString(),
        "stroke-miterlimit" => style.MiterLimit.ToString(CultureInfo.InvariantCulture),
        "stroke-dasharray" => $"{style.DashArray.Source}|{style.DashArray.Count}",
        _ => $"{style.DashOffset.Value.ToString(CultureInfo.InvariantCulture)}|{style.DashOffset.Relative}",
    };
}
