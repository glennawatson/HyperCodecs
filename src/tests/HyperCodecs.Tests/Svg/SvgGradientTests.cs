// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Svg.SvgTestFile;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks gradient paint servers.</summary>
public sealed class SvgGradientTests
{
    /// <summary>The two stops used by most gradients.</summary>
    private const string Stops = "<stop offset=\"0\" stop-color=\"red\"/><stop offset=\"1\" stop-color=\"blue\"/>";

    /// <summary>The number of pixels on the canvas.</summary>
    private const int Pixels = Side * Side;

    /// <summary>A linear gradient with an explicit axis in user space.</summary>
    private const string UserSpace = "<linearGradient id=\"g\" x1=\"4\" x2=\"12\" gradientUnits=\"userSpaceOnUse\"";

    /// <summary>A radial gradient opening tag.</summary>
    private const string Radial = "<radialGradient id=\"g\"";

    /// <summary>Fills the whole canvas with each gradient shape and checks whether it paints.</summary>
    /// <param name="definition">The gradient markup.</param>
    /// <param name="expectedPainted">The number of painted pixels.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments($"<linearGradient id=\"g\">{Stops}</linearGradient>", Pixels)]
    [Arguments($"{UserSpace} spreadMethod=\"repeat\">{Stops}</linearGradient>", Pixels)]
    [Arguments($"{UserSpace} spreadMethod=\"reflect\">{Stops}</linearGradient>", Pixels)]
    [Arguments($"<linearGradient id=\"g\" x1=\"0.5\" x2=\"0.5\">{Stops}</linearGradient>", Pixels)]
    [Arguments("<linearGradient id=\"g\"/>", 0)]
    [Arguments($"<linearGradient id=\"g\" gradientTransform=\"scale(0)\">{Stops}</linearGradient>", 0)]
    [Arguments($"<linearGradient id=\"g\" gradientTransform=\"rotate(45)\">{Stops}</linearGradient>", Pixels)]
    [Arguments("<linearGradient id=\"g\"><title/><stop offset=\"0.5\" stop-color=\"red\"/><stop offset=\"0.2\" stop-color=\"blue\"/></linearGradient>", Pixels)]
    [Arguments("<linearGradient id=\"g\" color=\"green\"><stop offset=\"50%\" stop-color=\"currentColor\"/><stop offset=\"1\" stop-opacity=\"0.5\" color=\"red\"/></linearGradient>", Pixels)]
    [Arguments($"<linearGradient id=\"g\" href=\"#b\"/><linearGradient id=\"b\">{Stops}</linearGradient>", Pixels)]
    [Arguments($"<linearGradient id=\"g\" href=\"#b\"/><radialGradient id=\"b\">{Stops}</radialGradient>", Pixels)]
    [Arguments($"<linearGradient id=\"g\" href=\"#b\">{Stops}</linearGradient><linearGradient id=\"b\" href=\"#g\"/>", Pixels)]
    [Arguments("<linearGradient id=\"g\" href=\"#r\"/><rect id=\"r\"/>", 0)]
    [Arguments($"{Radial}>{Stops}</radialGradient>", Pixels)]
    [Arguments($"{Radial} fx=\"2\" fy=\"2\" r=\"0.25\">{Stops}</radialGradient>", Pixels)]
    [Arguments($"{Radial} cx=\"0.5\" fx=\"1\" r=\"0.5\">{Stops}</radialGradient>", Pixels)]
    [Arguments($"{Radial} fr=\"0.25\" spreadMethod=\"repeat\">{Stops}</radialGradient>", Pixels)]
    [Arguments($"{Radial} spreadMethod=\"reflect\" r=\"0.2\">{Stops}</radialGradient>", Pixels)]
    [Arguments($"{Radial} r=\"0\">{Stops}</radialGradient>", Pixels)]
    [Arguments("<linearGradient id=\"g\"><stop offset=\"0.5\" stop-color=\"red\"/><stop offset=\"0.5\" stop-color=\"blue\"/></linearGradient>", Pixels)]
    [Arguments("<linearGradient id=\"g\"><stop offset=\"0.5\" stop-color=\"red\"/></linearGradient>", Pixels)]
    public async Task Render_Gradient_FillsTheShape(string definition, int expectedPainted, CancellationToken cancellationToken)
    {
        var body = $"<defs>{definition}</defs><rect width=\"16\" height=\"16\" fill=\"url(#g)\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(expectedPainted);
    }

    /// <summary>Stops following a chain of templates at the limit and keeps the stops it found.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LongTemplateChain_StopsAtTheLimit(CancellationToken cancellationToken)
    {
        const int Links = 40;
        var chain = new System.Text.StringBuilder();
        for (var link = 0; link < Links; link++)
        {
            _ = chain.Append($"<linearGradient id=\"l{link}\" href=\"#l{link + 1}\"/>");
        }

        var body = $"<defs>{chain}<linearGradient id=\"l{Links}\">{Stops}</linearGradient></defs><rect width=\"16\" height=\"16\" fill=\"url(#l0)\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Paints the last stop when the position cannot be represented.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ExtremeGradientTransform_StillPaints(CancellationToken cancellationToken)
    {
        const string Gradient = "<linearGradient id=\"g\" gradientTransform=\"scale(1e-38 1)\" gradientUnits=\"userSpaceOnUse\">";
        const string Body = $"<defs>{Gradient}{Stops}</linearGradient></defs><rect width=\"16\" height=\"16\" fill=\"url(#g)\"/>";

        await Assert.That(Painted(Render(Body, cancellationToken))).IsEqualTo(Pixels);
    }

    /// <summary>Runs from red on the left to blue on the right.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_LinearGradient_BlendsAcrossTheShape(CancellationToken cancellationToken)
    {
        var pixels = Render($"<defs><linearGradient id=\"g\">{Stops}</linearGradient></defs><rect width=\"16\" height=\"16\" fill=\"url(#g)\"/>", cancellationToken);

        await Assert.That(At(pixels, 0, 0x08) & 0xFF).IsGreaterThan(At(pixels, Side - 1, 0x08) & 0xFF);
        await Assert.That((At(pixels, Side - 1, 0x08) >> 16) & 0xFF).IsGreaterThan((At(pixels, 0, 0x08) >> 16) & 0xFF);
    }
}
