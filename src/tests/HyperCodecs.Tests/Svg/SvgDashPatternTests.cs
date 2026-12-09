// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Svg.SvgTestFile;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks dashed strokes across shapes, caps, joins, patterns and offsets.</summary>
public sealed class SvgDashPatternTests
{
    /// <summary>The number of tokens in the long dash list, giving more intervals than the inline storage.</summary>
    private const int LongListTokens = 40;

    /// <summary>Paints every combination of shape, cap, pattern and offset.</summary>
    /// <param name="shape">The shape element start, without its closing.</param>
    /// <param name="cap">The line cap.</param>
    /// <param name="pattern">The dash array.</param>
    /// <param name="offset">The dash offset.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task Render_DashedStroke_PaintsSomething(
        [Matrix(
            "<path d=\"M2 2H14V10H6\"",
            "<path d=\"M2 2H14V14H2Z\"",
            "<path d=\"M2 2H14M2 8H14\"",
            "<rect x=\"2\" y=\"2\" width=\"12\" height=\"12\"",
            "<circle cx=\"8\" cy=\"8\" r=\"6\"")] string shape,
        [Matrix("butt", "round", "square")] string cap,
        [Matrix("4 2", "1 3", "0 4", "10 1 2 1", "3", "50%")] string pattern,
        [Matrix("0", "1", "-2", "5", "30%")] string offset,
        CancellationToken cancellationToken)
    {
        var body = $"{shape} fill=\"none\" stroke=\"blue\" stroke-width=\"3\" stroke-linecap=\"{cap}\" stroke-linejoin=\"round\" stroke-dasharray=\"{pattern}\" stroke-dashoffset=\"{offset}\"/>";

        var visible = pattern != "0 4" || cap != "butt";

        await Assert.That(Painted(Render(body, cancellationToken)) > 0).IsEqualTo(visible);
    }

    /// <summary>Paints dashed strokes with each join and over a fill.</summary>
    /// <param name="join">The line join.</param>
    /// <param name="fill">The fill paint.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task Render_DashedJoin_PaintsSomething(
        [Matrix("miter", "bevel", "round")] string join,
        [Matrix("none", "red")] string fill,
        CancellationToken cancellationToken)
    {
        var body = $"<path d=\"M2 2L14 6L2 12\" fill=\"{fill}\" stroke=\"blue\" stroke-width=\"3\" stroke-linejoin=\"{join}\" stroke-dasharray=\"8 1\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsGreaterThan(0);
    }

    /// <summary>Uses rented scratch space for outlines and patterns longer than the inline storage.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LongPatternOnLongOutline_PaintsSomething(CancellationToken cancellationToken)
    {
        var list = string.Join(' ', Enumerable.Repeat("1", LongListTokens));
        var body = $"<circle cx=\"8\" cy=\"8\" r=\"6\" fill=\"none\" stroke=\"blue\" stroke-width=\"2\" stroke-dasharray=\"{list}\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsGreaterThan(0);
    }

    /// <summary>Handles a zero path length, which makes every dash infinite.</summary>
    /// <param name="offset">The dash offset.</param>
    /// <param name="fill">The fill paint.</param>
    /// <param name="cap">The line cap.</param>
    /// <param name="pattern">The dash array.</param>
    /// <param name="painted">Whether any pixel is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0", "blue", "butt", "2 2", true)]
    [Arguments("3", "blue", "butt", "2 2", true)]
    [Arguments("3", "none", "butt", "2 2", false)]
    [Arguments("0", "blue", "round", "0 4", true)]
    [Arguments("0", "none", "square", "0 4", true)]
    public async Task Render_ZeroPathLength_PaintsAccordingToTheInitialPhase(string offset, string fill, string cap, string pattern, bool painted, CancellationToken cancellationToken)
    {
        var dashes = $"stroke-dasharray=\"{pattern}\" stroke-dashoffset=\"{offset}\"";
        var body = $"<rect x=\"2\" y=\"2\" width=\"12\" height=\"12\" pathLength=\"0\" fill=\"{fill}\" stroke=\"red\" stroke-width=\"2\" stroke-linecap=\"{cap}\" {dashes}/>";

        await Assert.That(Painted(Render(body, cancellationToken)) > 0).IsEqualTo(painted);
    }

    /// <summary>Handles dashed outlines that have one point or none.</summary>
    /// <param name="path">The path data.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("M5 5")]
    [Arguments("M5 5Z")]
    [Arguments("M5 5L5 5")]
    public async Task Render_DashedDegenerateOutline_DoesNotThrow(string path, CancellationToken cancellationToken)
    {
        var body = $"<path d=\"{path}\" stroke=\"red\" stroke-width=\"4\" stroke-linecap=\"round\" stroke-dasharray=\"2 2\"/>";

        await Assert.That(Render(body, cancellationToken).Length).IsEqualTo(Side * Side * 0x04);
    }

    /// <summary>Handles dashed point lists that are empty.</summary>
    /// <param name="shape">The element markup.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<polygon points=\"\"")]
    [Arguments("<polyline points=\"\"")]
    [Arguments("<polyline")]
    [Arguments("<polygon points=\"5,5\"")]
    [Arguments("<polyline points=\"5,5\"")]
    public async Task Render_DashedEmptyPointList_PaintsNothing(string shape, CancellationToken cancellationToken)
    {
        var body = $"{shape} fill=\"none\" stroke=\"red\" stroke-dasharray=\"2 2\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Skips a dashed shape that lies outside the canvas, and clips a dashed shape by a path.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DashedOffscreenAndClipped_PaintsOnlyInside(CancellationToken cancellationToken)
    {
        var offscreen = Render("<rect x=\"100\" y=\"100\" width=\"12\" height=\"12\" fill=\"none\" stroke=\"red\" stroke-dasharray=\"2 2\"/>", cancellationToken);
        var clipped = Render(
            "<defs><clipPath id=\"c\"><rect width=\"4\" height=\"16\"/></clipPath></defs><path d=\"M0 8H16\" stroke=\"red\" stroke-width=\"4\" stroke-dasharray=\"2 2\" clip-path=\"url(#c)\"/>",
            cancellationToken);

        await Assert.That(Painted(offscreen)).IsEqualTo(0);
        await Assert.That(Painted(clipped)).IsGreaterThan(0);
    }
}
