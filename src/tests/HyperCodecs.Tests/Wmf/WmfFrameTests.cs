// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Wmf;
using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks how the natural page is read from a window or inferred from drawing records.</summary>
public sealed class WmfFrameTests
{
    /// <summary>The number of pixels in a bitmap row of the sample transfer.</summary>
    private const int BitmapSide = 0x02;

    /// <summary>The column of the first sample point.</summary>
    private const int FirstColumn = 0x02;

    /// <summary>The row of the first sample point.</summary>
    private const int FirstRow = 0x01;

    /// <summary>The column of the second sample point.</summary>
    private const int SecondColumn = 0x06;

    /// <summary>The row of the second sample point.</summary>
    private const int SecondRow = 0x05;

    /// <summary>Infers a page from the endpoints of a line.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_LineWithoutWindow_UsesTheEndpoints(CancellationToken cancellationToken)
    {
        var file = Create(0, Move(FirstColumn, FirstRow), Line(SecondColumn, SecondRow));

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(SecondColumn - FirstColumn + 1, SecondRow - FirstRow + 1));
    }

    /// <summary>Infers a page from the vertices of a polygon and the corners of shapes.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_ShapesWithoutWindow_UsesTheirBounds(CancellationToken cancellationToken)
    {
        var file = Create(
            0,
            Points(Polygon, FirstColumn, FirstRow, SecondColumn, FirstRow, SecondColumn, SecondRow),
            Shape(Rectangle, FirstColumn, FirstRow, FirstColumn, FirstRow),
            Shape(Ellipse, 0, 0, 0x03, 0x03),
            Pixel(RedColor, 0x09, 0));

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(0x0A, SecondRow + 1));
    }

    /// <summary>Infers a page from the destination of a bitmap transfer.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_BitmapWithoutWindow_UsesTheDestination(CancellationToken cancellationToken)
    {
        var bitmap = Bitmap(BitmapSide, -BitmapSide, 0x20, new byte[BitmapSide * BitmapSide * ImageSize.PixelBytes]);
        var file = Create(0, Stretch(SourceCopy, [BitmapSide, BitmapSide, 0, 0], [FirstColumn, FirstRow, BitmapSide, BitmapSide], bitmap));

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(BitmapSide, BitmapSide));
    }

    /// <summary>Refuses a file with neither a window nor any geometry to measure.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_NoWindowAndNoGeometry_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = Create(0, Record(SetBackgroundMode, 1));

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Uses the window origin and the absolute window extent as the page.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_WindowWithOriginAndNegativeExtent_UsesTheAbsoluteExtent(CancellationToken cancellationToken)
    {
        var file = Create(0, Record(SetWindowOrigin, FirstRow, FirstColumn), WindowExtent(-Side, -FirstColumn));

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(Side, FirstColumn));
    }

    /// <summary>Ignores a window that is declared after the first drawing record.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_WindowAfterDrawing_InfersFromTheDrawing(CancellationToken cancellationToken)
    {
        var file = Create(0, Shape(Rectangle, 0, 0, FirstColumn, FirstColumn), WindowExtent(Side, Side));

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(FirstColumn, FirstColumn));
    }

    /// <summary>Infers the page when the window has a zero extent on one axis.</summary>
    /// <param name="width">The window width.</param>
    /// <param name="height">The window height.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, Side)]
    [Arguments(Side, 0)]
    public async Task ReadSize_WindowWithAZeroAxis_InfersFromTheDrawing(int width, int height, CancellationToken cancellationToken)
    {
        var file = Create(0, WindowExtent(width, height), Pixel(RedColor, FirstColumn, FirstRow));

        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(new(1, 1));
    }
}
