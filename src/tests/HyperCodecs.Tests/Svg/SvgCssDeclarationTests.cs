// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks how one style declaration is read and refused.</summary>
public sealed class SvgCssDeclarationTests
{
    /// <summary>Reads the property, value and important flag of a declaration.</summary>
    /// <param name="text">The declaration text.</param>
    /// <param name="property">The expected property.</param>
    /// <param name="value">The expected value.</param>
    /// <param name="important">The expected flag.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("fill:red", "Fill", "red", false)]
    [Arguments(" FILL : red ", "Fill", "red", false)]
    [Arguments("fill:red !important", "Fill", "red", true)]
    [Arguments("fill:red!IMPORTANT", "Fill", "red", true)]
    [Arguments("fill:red/* c */", "Fill", "red", false)]
    [Arguments("fi\\6c l:red", "Fill", "red", false)]
    [Arguments("\\66 ill:red", "Fill", "red", false)]
    [Arguments("f\\ill:red", "Fill", "red", false)]
    [Arguments("/* c */fill/* d */:red", "Fill", "red", false)]
    [Arguments("stroke-width:2", "StrokeWidth", "2", false)]
    public async Task Read_SupportedDeclaration_ReturnsTheParts(string text, string property, string value, bool important)
    {
        var remaining = text.AsMemory();

        var read = SvgCssDeclaration.Read(ref remaining, out var declaration);

        await Assert.That(read).IsTrue();
        await Assert.That(declaration.Property.ToString()).IsEqualTo(property);
        await Assert.That(declaration.Value.ToString()).IsEqualTo(value);
        await Assert.That(declaration.Important).IsEqualTo(important);
    }

    /// <summary>Returns an empty declaration for unknown, malformed or unusable text.</summary>
    /// <param name="text">The declaration text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("unknown:1")]
    [Arguments("no colon")]
    [Arguments("fill")]
    [Arguments("fill:red !other")]
    [Arguments("fill:not-a-colour")]
    [Arguments("\\:x:red")]
    [Arguments("fill\\ x:red")]
    [Arguments("0fill:red")]
    [Arguments("1\\61:red")]
    [Arguments("x\\:red")]
    [Arguments("a\\62 c d:red")]
    [Arguments("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa:1")]
    [Arguments("\\61 aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa:1")]
    public async Task Read_UnusableDeclaration_ReturnsNothing(string text)
    {
        var remaining = text.AsMemory();

        var read = SvgCssDeclaration.Read(ref remaining, out var declaration);

        await Assert.That(read).IsTrue();
        await Assert.That(declaration.Property).IsEqualTo(SvgStyle.Property.Other);
    }

    /// <summary>Consumes declarations one at a time and reports when the text is used up.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TwoDeclarations_ConsumesBoth()
    {
        var remaining = "fill:red;stroke:blue".AsMemory();

        var first = SvgCssDeclaration.Read(ref remaining, out var one);
        var second = SvgCssDeclaration.Read(ref remaining, out var two);
        var third = SvgCssDeclaration.Read(ref remaining, out var none);

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsTrue();
        await Assert.That(third).IsFalse();
        await Assert.That(one.Property).IsEqualTo(SvgStyle.Property.Fill);
        await Assert.That(two.Property).IsEqualTo(SvgStyle.Property.Stroke);
        await Assert.That(none.Property).IsEqualTo(SvgStyle.Property.Other);
    }
}
