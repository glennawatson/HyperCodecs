// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Svg.SvgTestFile;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks clip path resolution and the properties clip definitions inherit.</summary>
public sealed class SvgClipPathsTests
{
    /// <summary>The number of pixels in the clipped quarter of the canvas.</summary>
    private const int Quarter = 64;

    /// <summary>The number of pixels in the four by four clip.</summary>
    private const int Small = 16;

    /// <summary>Clips a full canvas rectangle with each clip definition and counts what remains.</summary>
    /// <param name="clip">The clipPath element markup, with the id c.</param>
    /// <param name="expected">The number of painted pixels.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<clipPath id=\"c\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\" clipPathUnits=\"objectBoundingBox\"><rect width=\"0.5\" height=\"0.5\"/></clipPath>", Quarter)]
    [Arguments("<clipPath id=\"c\"><g><rect width=\"4\" height=\"4\"/></g></clipPath>", 0)]
    [Arguments("<clipPath id=\"c\"><rect width=\"4\" height=\"4\" transform=\"scale(0)\"/></clipPath>", 0)]
    [Arguments("<clipPath id=\"c\"><rect width=\"4\" height=\"4\" display=\"none\"/></clipPath>", 0)]
    [Arguments("<clipPath id=\"c\"><rect width=\"0\" height=\"4\"/></clipPath>", 0)]
    [Arguments("<clipPath id=\"c\" visibility=\"hidden\"><rect width=\"4\" height=\"4\"/></clipPath>", 0)]
    [Arguments("<clipPath id=\"c\" visibility=\"collapse\"><rect width=\"4\" height=\"4\"/></clipPath>", 0)]
    [Arguments("<clipPath id=\"c\" visibility=\"hidden\"><rect width=\"4\" height=\"4\" visibility=\"visible\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\" visibility=\"bogus\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\" color=\"red\" clip-rule=\"bogus\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\" color=\"bogus\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\" clip-rule=\"evenodd\"><path d=\"M0 0H8V8H0Z M2 2H6V6H2Z\"/></clipPath>", 48)]
    [Arguments("<clipPath id=\"c\" clip-rule=\"evenodd\"><path clip-rule=\"nonzero\" d=\"M0 0H8V8H0Z M2 2H6V6H2Z\"/></clipPath>", 64)]
    [Arguments("<clipPath id=\"c\"><polygon points=\"0,0 4,0 4,4 0,4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\"><polygon points=\"2,0 4,2 2,4 0,2\"/></clipPath>", 12)]
    [Arguments("<clipPath id=\"c\" clip-path=\"url(#d)\"><rect width=\"8\" height=\"8\"/></clipPath><clipPath id=\"d\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\" clip-path=\"url(#c)\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    [Arguments("<clipPath id=\"c\"><rect width=\"8\" height=\"8\" clip-path=\"url(#d)\"/></clipPath><clipPath id=\"d\"><rect width=\"4\" height=\"4\"/></clipPath>", Small)]
    public async Task Render_ClipPath_KeepsOnlyTheClippedPixels(string clip, int expected, CancellationToken cancellationToken)
    {
        var body = $"<defs>{clip}</defs><rect width=\"16\" height=\"16\" clip-path=\"url(#c)\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(expected);
    }

    /// <summary>Ignores references that are not local fragment URLs of a clip path.</summary>
    /// <param name="reference">The clip-path value.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("url(#c)")]
    [Arguments("url('#c')")]
    [Arguments("url(&quot;#c&quot;)")]
    [Arguments("  url( #c )  ")]
    public async Task Render_ClipPathReference_AcceptsFragmentUrls(string reference, CancellationToken cancellationToken)
    {
        var body = $"<defs><clipPath id=\"c\"><rect width=\"4\" height=\"4\"/></clipPath></defs><rect width=\"16\" height=\"16\" clip-path=\"{reference}\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(Small);
    }

    /// <summary>Leaves the shape unclipped for other kinds of reference.</summary>
    /// <param name="reference">The clip-path value.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("none")]
    [Arguments("url(#c")]
    [Arguments("url(other.svg#c)")]
    [Arguments("url(#)")]
    [Arguments("url(#missing)")]
    [Arguments("url(#r)")]
    [Arguments("")]
    public async Task Render_OtherClipPathReference_LeavesTheShapeUnclipped(string reference, CancellationToken cancellationToken)
    {
        var body = $"<defs><clipPath id=\"c\"><rect width=\"4\" height=\"4\"/></clipPath><rect id=\"r\"/></defs><rect width=\"16\" height=\"16\" clip-path=\"{reference}\"/>";

        await Assert.That(Painted(Render(body, cancellationToken))).IsEqualTo(Side * Side);
    }

    /// <summary>Leaves a shape with no width or no height unclipped when the clip uses its bounding box.</summary>
    /// <param name="shape">The degenerate shape markup.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<path d=\"M0 8H16\" stroke=\"red\"/>")]
    [Arguments("<path d=\"M8 0V16\" stroke=\"red\"/>")]
    public async Task Render_BoundingBoxClipOnThinShape_IsIgnored(string shape, CancellationToken cancellationToken)
    {
        const string Clip = "<defs><clipPath id=\"c\" clipPathUnits=\"objectBoundingBox\"><rect width=\"0.5\" height=\"0.5\"/></clipPath></defs>";
        var clipped = Render(Clip + shape.Replace("/>", " clip-path=\"url(#c)\"/>", StringComparison.Ordinal), cancellationToken);
        var plain = Render(shape, cancellationToken);

        await Assert.That(Painted(clipped)).IsEqualTo(Painted(plain));
    }
}
