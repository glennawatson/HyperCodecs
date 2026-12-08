// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks how paint values are validated and read.</summary>
public sealed class SvgPaintTests
{
    /// <summary>Accepts solid colors and local references with a solid fallback.</summary>
    /// <param name="text">The paint text.</param>
    /// <param name="expected">Whether the paint is supported.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("red", true)]
    [Arguments("none", true)]
    [Arguments("currentColor", true)]
    [Arguments("url(#a)", true)]
    [Arguments("url(#a) red", true)]
    [Arguments("url(#a) bogus", false)]
    [Arguments("url()", false)]
    [Arguments("url(#a", false)]
    [Arguments("bogus", false)]
    public async Task IsSupportedCssValue_Text_ChecksThePaint(string text, bool expected) =>
        await Assert.That(SvgPaint.IsSupportedCssValue(text)).IsEqualTo(expected);

    /// <summary>Reads references, keywords and colors, keeping the fallback for unknown text.</summary>
    /// <param name="text">The paint text.</param>
    /// <param name="reference">The expected reference name.</param>
    /// <param name="current">Whether the paint is current color.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("url(#grad) red", "grad", false)]
    [Arguments("url( '#grad' )", "grad", false)]
    [Arguments("url(grad)", "", false)]
    [Arguments("url(#)", "", false)]
    [Arguments("currentColor", "", true)]
    [Arguments("none", "", false)]
    [Arguments("red", "", false)]
    public async Task Read_Text_ReturnsThePaint(string text, string reference, bool current)
    {
        var paint = SvgPaint.Read(text.AsMemory(), default);

        await Assert.That(paint.Reference.ToString()).IsEqualTo(reference);
        await Assert.That(paint.Current).IsEqualTo(current);
    }

    /// <summary>Keeps the inherited paint when the text cannot be read.</summary>
    /// <param name="text">The paint text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("url(#a")]
    [Arguments("bogus")]
    public async Task Read_Unreadable_KeepsTheFallback(string text)
    {
        var fallback = new SvgPaint(default, true, default);

        await Assert.That(SvgPaint.Read(text.AsMemory(), fallback)).IsEqualTo(fallback);
    }
}
