// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Svg.SvgTestFile;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks containers, viewports and references.</summary>
public sealed class SvgSceneTests
{
    /// <summary>Red at half opacity.</summary>
    private const uint HalfRed = 0x800000FF;

    /// <summary>Renders a root element that has no content and no end tag.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EmptyRootElement_PaintsNothing(CancellationToken cancellationToken)
    {
        var pixels = RenderDocument("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"16\" height=\"16\"/>", Side, Side, cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Ignores text and comments between child elements.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_TextAndCommentChildren_AreIgnored(CancellationToken cancellationToken) =>
        await Assert.That(At(Render("<g>text<!-- note --><rect width=\"4\" height=\"4\" fill=\"red\"/> </g>", cancellationToken), 1, 1)).IsEqualTo(Red);

    /// <summary>Skips an empty group and keeps drawing.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EmptyGroup_DrawsTheNextShape(CancellationToken cancellationToken) =>
        await Assert.That(At(Render("<g/><rect width=\"4\" height=\"4\" fill=\"red\"/>", cancellationToken), 1, 1)).IsEqualTo(Red);

    /// <summary>Draws nothing for viewports with no area or no mapping.</summary>
    /// <param name="body">The markup.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<svg width=\"0\" height=\"8\"><rect width=\"4\" height=\"4\" fill=\"red\"/></svg>")]
    [Arguments("<svg width=\"8\" height=\"0\"><rect width=\"4\" height=\"4\" fill=\"red\"/></svg>")]
    [Arguments("<svg width=\"8\" height=\"8\" viewBox=\"0 0 0 8\"><rect width=\"4\" height=\"4\" fill=\"red\"/></svg>")]
    [Arguments("<svg width=\"8\" height=\"8\" viewBox=\"0 0 8 0\"><rect width=\"4\" height=\"4\" fill=\"red\"/></svg>")]
    [Arguments("<g transform=\"scale(0)\"><svg width=\"8\" height=\"8\"><rect width=\"4\" height=\"4\" fill=\"red\"/></svg></g>")]
    public async Task Render_EmptyViewport_PaintsNothing(string body, CancellationToken cancellationToken) =>
        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(0);

    /// <summary>Clips a nested viewport unless overflow is visible.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_NestedViewport_ClipsUnlessOverflowIsVisible(CancellationToken cancellationToken)
    {
        const string Content = "<rect width=\"16\" height=\"16\" fill=\"red\"/>";
        var clipped = Render($"<svg x=\"2\" y=\"2\" width=\"4\" height=\"4\">{Content}</svg>", cancellationToken);
        var open = Render($"<svg x=\"2\" y=\"2\" width=\"4\" height=\"4\" overflow=\"visible\">{Content}</svg>", cancellationToken);

        await Assert.That(Painted(clipped)).IsEqualTo(0x10);
        await Assert.That(Painted(open)).IsGreaterThan(0x10);
    }

    /// <summary>Draws a symbol or a nested svg through use with its own size.</summary>
    /// <param name="target">The referenced element markup.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<symbol id=\"t\" viewBox=\"0 0 2 2\"><rect width=\"2\" height=\"2\" fill=\"red\"/></symbol>")]
    [Arguments("<svg id=\"t\" viewBox=\"0 0 2 2\"><rect width=\"2\" height=\"2\" fill=\"red\"/></svg>")]
    public async Task Render_UseOfViewportElement_ScalesTheContent(string target, CancellationToken cancellationToken)
    {
        var pixels = Render($"<defs>{target}</defs><use href=\"#t\" width=\"8\" height=\"8\"/>", cancellationToken);

        await Assert.That(At(pixels, 1, 1)).IsEqualTo(Red);
        await Assert.That(At(pixels, 0x07, 0x07)).IsEqualTo(Red);
        await Assert.That(At(pixels, 0x09, 0x09)).IsEqualTo(0U);
    }

    /// <summary>Draws referenced groups and rectangles, including ones that cannot be cached.</summary>
    /// <param name="target">The referenced element markup.</param>
    /// <param name="expected">The pixel at the centre of the first instance.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<g id=\"t\" opacity=\"0.5\"><rect width=\"4\" height=\"4\" fill=\"red\"/></g>", HalfRed)]
    [Arguments("<g id=\"t\"/>", 0U)]
    [Arguments("<a id=\"t\"/>", 0U)]
    [Arguments("<g id=\"t\"><circle cx=\"2\" cy=\"2\" r=\"2\" fill=\"red\"/></g>", Red)]
    [Arguments("<g id=\"t\"><rect width=\"4\" height=\"4\" fill=\"red\"/></g>", Red)]
    [Arguments("<rect id=\"t\" width=\"4\" height=\"4\" fill=\"red\"/>", Red)]
    [Arguments("<rect id=\"t\" width=\"4\" height=\"4\" fill=\"red\" opacity=\"0.5\"/>", HalfRed)]
    [Arguments("<rect id=\"t\" width=\"4\" height=\"4\" fill=\"red\" display=\"none\"/>", 0U)]
    [Arguments("<rect id=\"t\" width=\"4\" height=\"4\" rx=\"1\" fill=\"red\"/>", Red)]
    [Arguments("<rect id=\"t\" width=\"4\" height=\"4\" fill=\"red\" visibility=\"hidden\"/>", 0U)]
    [Arguments("<rect id=\"t\" width=\"4\" height=\"4\" fill=\"red\" clip-path=\"url(#c)\"/>", Red)]
    public async Task Render_RepeatedUse_DrawsEveryInstance(string target, uint expected, CancellationToken cancellationToken)
    {
        var body = $"<defs><clipPath id=\"c\"><rect width=\"4\" height=\"4\"/></clipPath>{target}</defs><use href=\"#t\"/><use href=\"#t\" x=\"8\"/><use href=\"#t\" x=\"8\" y=\"8\"/>";

        var pixels = Render(body, cancellationToken);

        await Assert.That(At(pixels, 0x02, 0x02)).IsEqualTo(expected);
        await Assert.That(At(pixels, 0x0A, 0x02)).IsEqualTo(expected);
        await Assert.That(At(pixels, 0x0A, 0x0A)).IsEqualTo(expected);
    }

    /// <summary>Skips scripts, foreign content and elements from other namespaces with all their children.</summary>
    /// <param name="skipped">The markup that must be skipped.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<script>var a = 1;</script>")]
    [Arguments("<script/>")]
    [Arguments("<foreignObject><div xmlns=\"http://www.w3.org/1999/xhtml\"><b>text</b></div></foreignObject>")]
    [Arguments("<foreignObject/>")]
    [Arguments("<x:thing xmlns:x=\"urn:other\"><x:rect width=\"16\" height=\"16\"/></x:thing>")]
    [Arguments("<x:thing xmlns:x=\"urn:other\"/>")]
    public async Task Render_UnsupportedElements_AreSkippedWithTheirChildren(string skipped, CancellationToken cancellationToken)
    {
        var pixels = Render($"{skipped}<rect width=\"4\" height=\"4\" fill=\"red\"/>", cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0x10);
    }

    /// <summary>Refuses documents nested deeper than the limit.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_TooDeeplyNested_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int Depth = 200;
        var body = string.Concat(Enumerable.Repeat("<g>", Depth)) + string.Concat(Enumerable.Repeat("</g>", Depth));

        await Assert.That(() => Render(body, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Survives transforms that overflow to infinity.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_OverflowingTransform_DoesNotThrow(CancellationToken cancellationToken)
    {
        var pixels = Render("<rect width=\"10\" height=\"10\" transform=\"scale(1e30) scale(1e30)\"/>", cancellationToken);

        await Assert.That(pixels.Length).IsEqualTo(Side * Side * 0x04);
    }

    /// <summary>Ignores a use that points at itself, at a missing id or at nothing.</summary>
    /// <param name="markup">The use element.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<use id=\"u\" href=\"#u\"/>")]
    [Arguments("<use href=\"#missing\"/>")]
    [Arguments("<use/>")]
    public async Task Render_BrokenUse_PaintsNothing(string markup, CancellationToken cancellationToken) =>
        await Assert.That(Painted(Render(markup, cancellationToken))).IsEqualTo(0);
}
