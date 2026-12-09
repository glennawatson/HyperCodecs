// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfPlusTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks fills through rotated and degenerate transforms, and the ellipse test.</summary>
public sealed class EmfPlusSurfaceTests
{
    /// <summary>The device row, at a pixel center, that a flattened shape collapses onto.</summary>
    private const float FlatRow = 3.5F;

    /// <summary>The rotation, in degrees, of the diamond tests.</summary>
    private const float QuarterTurnHalf = 45;

    /// <summary>Fills a rotated rectangle, whose rows are too narrow for a whole vector.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RotatedRectangle_FillsTheDiamond(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(RotateWorldType, 0, Floats(QuarterTurnHalf)),
                Record(TranslateWorldType, AppendFlag, Floats(0x04, 0)),
                Rectangle(RedArgb, 0, 0, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x04, 1)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x04, 0x03)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x02, 0)).IsEqualTo(0U);
    }

    /// <summary>Fills a rotated ellipse, whose rows are too narrow for a whole vector.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RotatedEllipse_FillsTheCenter(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(RotateWorldType, 0, Floats(QuarterTurnHalf)),
                Record(TranslateWorldType, AppendFlag, Floats(0x04, 0)),
                Ellipse(RedArgb, 0, 0, 0x03, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x04, 1)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x07, 0x07)).IsEqualTo(0U);
    }

    /// <summary>Fills a wide ellipse across several vectors and a scalar tail.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_WideEllipse_FillsTheCenterRow(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Ellipse(RedArgb, 0, 0, Side - 1, 0x06)), cancellationToken);

        await Assert.That(Pixel(pixels, 0x03, 0x03)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x07, 0x03)).IsEqualTo(0U);
    }

    /// <summary>Paints nothing through a transform that flattens the shape to a line.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_SingularTransform_PaintsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SetWorldType, 0, Floats(1, 0, 0, 0, 0, FlatRow)),
                Ellipse(RedArgb, 0, 0, 0x04, 0x04)),
            cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Blends a half-transparent fill over each channel of the background.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_TranslucentFill_BlendsWithTheBackground(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(ClearType, 0, Words(0xFF00FF00)),
                Rectangle(0x80FF0000, 0, 0, 0x02, 0x02),
                Rectangle(0x4000FF00, 0x04, 0x04, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(0xFF007F80U);
        await Assert.That(Pixel(pixels, 0x04, 0x04)).IsEqualTo(0xFF00FF00U);
        await Assert.That(Pixel(pixels, 0x07, 0x07)).IsEqualTo(0xFF00FF00U);
    }
}
