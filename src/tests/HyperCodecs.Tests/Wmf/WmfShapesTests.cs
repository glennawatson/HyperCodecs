// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the rectangle and ellipse records.</summary>
public sealed class WmfShapesTests
{
    /// <summary>The left and top edge of the sample rectangle.</summary>
    private const int Near = 0x01;

    /// <summary>The right and bottom edge of the sample rectangle.</summary>
    private const int Far = 0x05;

    /// <summary>The number of pixels in the sample rectangle.</summary>
    private const int RectanglePixels = 0x10;

    /// <summary>The number of pixels in the border of the sample rectangle.</summary>
    private const int BorderPixels = 0x0C;

    /// <summary>The first pixel of the sample rectangle's interior.</summary>
    private const int Inside = 0x02;

    /// <summary>The center row of the sample ellipse.</summary>
    private const int CenterRow = 0x03;

    /// <summary>The center column of the sample ellipse.</summary>
    private const int CenterColumn = 0x04;

    /// <summary>The number of pixels of the partly visible rectangle.</summary>
    private const int PartlyVisiblePixels = 0x09;

    /// <summary>Fills a rectangle with the default pen and brush.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Rectangle_OutlinesTheFill(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(Rectangle, Near, Near, Far, Far)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(RectanglePixels);
        await Assert.That(At(pixels, Near, Near)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, Far - 1, Far - 1)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, Far, Far)).IsEqualTo(0U);
    }

    /// <summary>Fills a rectangle without an outline or without a fill.</summary>
    /// <param name="nullPen">Whether the pen is the null pen.</param>
    /// <param name="expectedPainted">The number of painted pixels.</param>
    /// <param name="expectedInside">The expected interior pixel.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, RectanglePixels, WhitePixel)]
    [Arguments(false, BorderPixels, 0U)]
    public async Task Render_RectangleWithOneNullTool_PaintsTheOther(bool nullPen, int expectedPainted, uint expectedInside, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SelectObject, nullPen ? NullPen : NullBrush), Shape(Rectangle, Near, Near, Far, Far)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(expectedPainted);
        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(expectedInside);
    }

    /// <summary>Paints nothing with a null pen and a null brush.</summary>
    /// <param name="function">The rectangle or ellipse function.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Rectangle)]
    [Arguments(Ellipse)]
    public async Task Render_ShapeWithNullPenAndBrush_PaintsNothing(ushort function, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SelectObject, NullPen), Record(SelectObject, NullBrush), Shape(function, Near, Near, Far, Far)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Draws a rectangle that is one pixel wide.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_OnePixelWideRectangle_PaintsOnlyTheOutline(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(Rectangle, CenterRow, Near, CenterColumn, Far)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(CenterColumn);
        await Assert.That(At(pixels, CenterRow, Near)).IsEqualTo(BlackPixel);
    }

    /// <summary>Clips a rectangle that starts left of and above the page.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RectangleStartingOffThePage_PaintsTheVisiblePart(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(Rectangle, -Inside, -Inside, CenterRow, CenterRow)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(PartlyVisiblePixels);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, Inside, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0, Inside)).IsEqualTo(BlackPixel);
    }

    /// <summary>Paints nothing for shapes that lie wholly outside the page.</summary>
    /// <param name="function">The rectangle or ellipse function.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Rectangle)]
    [Arguments(Ellipse)]
    public async Task Render_ShapeOutsideThePage_PaintsNothing(ushort function, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(function, Side + Near, Side + Near, Side + Far, Side + Far)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Fills an ellipse with an outline pixel and an inset fill.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Ellipse_OutlinesTheFill(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(Ellipse, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(At(pixels, CenterColumn, CenterRow)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, 0, CenterRow)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, CenterRow, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(0U);
    }

    /// <summary>Fills an ellipse with only a brush or only a pen.</summary>
    /// <param name="nullPen">Whether the pen is the null pen.</param>
    /// <param name="expectedEdge">The expected pixel on the outer edge of the middle row.</param>
    /// <param name="expectedCenter">The expected pixel at the center.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, WhitePixel, WhitePixel)]
    [Arguments(false, BlackPixel, 0U)]
    public async Task Render_EllipseWithOneNullTool_PaintsTheOther(bool nullPen, uint expectedEdge, uint expectedCenter, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SelectObject, nullPen ? NullPen : NullBrush), Shape(Ellipse, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(At(pixels, 0, CenterRow)).IsEqualTo(expectedEdge);
        await Assert.That(At(pixels, CenterColumn, CenterRow)).IsEqualTo(expectedCenter);
    }

    /// <summary>Draws ellipses too thin to have an inset fill.</summary>
    /// <param name="width">The ellipse width.</param>
    /// <param name="height">The ellipse height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, 0x02)]
    [Arguments(1, Far)]
    [Arguments(Far, 1)]
    public async Task Render_ThinEllipse_PaintsTheOutlineOnly(int width, int height, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(Ellipse, Near, Near, Near + width, Near + height)), cancellationToken);

        await Assert.That(Painted(pixels)).IsGreaterThan(0);
        await Assert.That(Array.TrueForAll(Distinct(pixels), static pixel => pixel is 0U or BlackPixel)).IsTrue();
    }

    /// <summary>Draws an ellipse that is cut by the page edge.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EllipseStartingOffThePage_PaintsTheVisiblePart(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Shape(Ellipse, -Far, -Far, Far, Far)), cancellationToken);

        await Assert.That(At(pixels, 0, 0)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, Far, Far)).IsEqualTo(0U);
    }

    /// <summary>Lists the distinct pixel values of a page.</summary>
    /// <param name="pixels">The RGBA bytes.</param>
    /// <returns>The distinct values.</returns>
    private static uint[] Distinct(byte[] pixels)
    {
        HashSet<uint> values = [];
        for (var offset = 0; offset < pixels.Length; offset += sizeof(uint))
        {
            _ = values.Add(BitConverter.ToUInt32(pixels, offset));
        }

        return [.. values];
    }
}
