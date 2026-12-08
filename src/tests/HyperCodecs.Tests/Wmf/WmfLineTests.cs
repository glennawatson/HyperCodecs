// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the single-pixel pen strokes of line records.</summary>
public sealed class WmfLineTests
{
    /// <summary>The farthest column a line in the sample page reaches.</summary>
    private const int LastColumn = Side - 1;

    /// <summary>The row of the shallow sample lines.</summary>
    private const int ShallowRow = 0x03;

    /// <summary>The row below the page.</summary>
    private const int BelowPage = Side + 0x04;

    /// <summary>The number of pixels in a line that steps seven columns or rows.</summary>
    private const int SevenPixels = 0x07;

    /// <summary>Draws a shallow line, which steps along the columns.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ShallowLine_StopsBeforeTheEndPoint(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(0, 0), Line(LastColumn, ShallowRow)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(SevenPixels);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0x02, 1)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0x06, ShallowRow)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, LastColumn, ShallowRow)).IsEqualTo(0U);
    }

    /// <summary>Draws a shallow line from right to left.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ShallowLineRightToLeft_IncludesTheStartPoint(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(LastColumn, ShallowRow), Line(0, 0)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(SevenPixels);
        await Assert.That(At(pixels, LastColumn, ShallowRow)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 1, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(0U);
    }

    /// <summary>Draws a steep line, which steps along the rows.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_SteepLine_StopsBeforeTheEndPoint(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(0, 0), Line(ShallowRow, LastColumn)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(SevenPixels);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 1, 0x02)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, ShallowRow, 0x06)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, ShallowRow, LastColumn)).IsEqualTo(0U);
    }

    /// <summary>Draws a steep line from bottom to top.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_SteepLineBottomToTop_IncludesTheStartPoint(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(ShallowRow, LastColumn), Line(0, 0)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(SevenPixels);
        await Assert.That(At(pixels, ShallowRow, LastColumn)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(0U);
    }

    /// <summary>Keeps the slope of a line when its ends lie outside the page.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DiagonalLargerThanThePage_PaintsTheVisibleDiagonal(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(-0x04, -0x04), Line(Side + ShallowRow, Side + ShallowRow)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(Side);
        await Assert.That(At(pixels, 0, 0)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, LastColumn, LastColumn)).IsEqualTo(BlackPixel);
    }

    /// <summary>Paints only the rows of a line that fall inside the page.</summary>
    /// <param name="startRow">The row of the start point.</param>
    /// <param name="endRow">The row of the end point.</param>
    /// <param name="expected">The number of painted pixels.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-0x04, ShallowRow, 0x03)]
    [Arguments(0x04, BelowPage - 1, 0x04)]
    public async Task Render_LineLeavingThePageVertically_PaintsTheVisiblePart(int startRow, int endRow, int expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(0, startRow), Line(LastColumn, endRow)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(expected);
    }

    /// <summary>Paints nothing for lines that miss the page.</summary>
    /// <param name="startColumn">The column of the start point.</param>
    /// <param name="startRow">The row of the start point.</param>
    /// <param name="endColumn">The column of the end point.</param>
    /// <param name="endRow">The row of the end point.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, -0x0A, LastColumn, -ShallowRow)]
    [Arguments(0, BelowPage, LastColumn, BelowPage + 0x07)]
    [Arguments(-0x14, 0, -0x0A, ShallowRow)]
    [Arguments(0, -0x14, 0x02, -0x0A)]
    [Arguments(0, -1, LastColumn, -1)]
    [Arguments(0, Side, LastColumn, Side)]
    [Arguments(0x02, 0x02, 0x02, 0x02)]
    public async Task Render_LineOutsideThePage_PaintsNothing(int startColumn, int startRow, int endColumn, int endRow, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(startColumn, startRow), Line(endColumn, endRow)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Draws a horizontal line from right to left without its end point.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_HorizontalLineRightToLeft_IncludesTheStartPoint(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Move(0x05, 0x02), Line(1, 0x02)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0x04);
        await Assert.That(At(pixels, 0x05, 0x02)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, 1, 0x02)).IsEqualTo(0U);
    }

    /// <summary>Paints nothing with a null pen or an empty clipping rectangle.</summary>
    /// <param name="useNullPen">Whether to select the null pen.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Render_NullPenOrEmptyClip_PaintsNothing(bool useNullPen, CancellationToken cancellationToken)
    {
        var setup = useNullPen ? Record(SelectObject, NullPen) : Shape(IntersectClip, 1, 1, 1, 1);
        var pixels = Render(Simple(setup, Move(0, 0), Line(LastColumn, LastColumn)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Draws a line with a colored one-pixel pen.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ColoredPen_DrawsInThePenColor(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Pen(0, 1, GreenColor), Record(SelectObject, 0), Move(0, 0), Line(LastColumn, 0)), cancellationToken);

        await Assert.That(At(pixels, 0x03, 0)).IsEqualTo(GreenPixel);
    }
}
