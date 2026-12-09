// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Xml;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks transform lists.</summary>
public sealed class SvgTransformsTests
{
    /// <summary>The allowed error when comparing computed points.</summary>
    private const float Tolerance = 0.001F;

    /// <summary>Moves the origin by each transform and checks where it lands.</summary>
    /// <param name="text">The transform list.</param>
    /// <param name="x">The expected x of the transformed point.</param>
    /// <param name="y">The expected y of the transformed point.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("translate(3)", 4F, 2F)]
    [Arguments("translate(3 4)", 4F, 6F)]
    [Arguments("scale(2)", 2F, 4F)]
    [Arguments("scale(2 3)", 2F, 6F)]
    [Arguments("rotate(90)", -2F, 1F)]
    [Arguments("rotate(90 1 2)", 1F, 2F)]
    [Arguments("matrix(1 0 0 1 5 6)", 6F, 8F)]
    [Arguments("skewX(45)", 3F, 2F)]
    [Arguments("skewY(45)", 1F, 3F)]
    [Arguments("translate(1) , scale(2)", 3F, 4F)]
    [Arguments("  scale(2)  translate(1)  ", 4F, 4F)]
    [Arguments("", 1F, 2F)]
    public async Task Read_List_MapsThePoint(string text, float x, float y)
    {
        var matrix = SvgTransforms.Read(text);

        var point = Vector2.Transform(new(1, 0x02), matrix);

        await Assert.That(point.X).IsEqualTo(x).Within(Tolerance);
        await Assert.That(point.Y).IsEqualTo(y).Within(Tolerance);
    }

    /// <summary>Refuses lists that are malformed, have extra arguments or use unknown names.</summary>
    /// <param name="text">The transform list.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("scale")]
    [Arguments("scale 2)")]
    [Arguments(")scale(2")]
    [Arguments("scale(2 3 4)")]
    [Arguments("shear(2)")]
    [Arguments("translate()")]
    [Arguments("matrix(1 2 3)")]
    public async Task Read_BadList_ThrowsInvalidData(string text) =>
        await Assert.That(() => SvgTransforms.Read(text)).Throws<InvalidDataException>();

    /// <summary>Reads the transform of an element, treating none as the identity.</summary>
    /// <param name="attribute">The transform attribute value.</param>
    /// <param name="expected">The expected x of the moved origin.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("none", 0F)]
    [Arguments("translate(4)", 4F)]
    public async Task Local_Attribute_ReadsTheTransform(string attribute, float expected)
    {
        using var reader = XmlReader.Create(new StringReader($"<g transform=\"{attribute}\"/>"), new() { Async = true });
        _ = await reader.MoveToContentAsync();

        var matrix = SvgTransforms.Local(reader);

        await Assert.That(matrix.Translation.X).IsEqualTo(expected);
    }
}
