// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks line, stroke and fill rasterization through recorded drawing commands.</summary>
public sealed class EmfSurfaceTests
{
    /// <summary>Opaque black as a packed output pixel.</summary>
    private const uint Black = 0xFF000000;

    /// <summary>Draws a wide pen as a flat-ended band around the segment.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WidePen_StrokesABand(CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Pen(1, 0x03, RedReference), Select(1), Points(PolylineType, 0x02, 0x05, 0x0A, 0x05)), cancellationToken);

        await Assert.That(Pixel(pixels, 0x05, 0x03)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x05, 0x06)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x05, 0x02)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x02, 0x04)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 1, 0x04)).IsEqualTo(0U);
    }

    /// <summary>Draws nothing for a wide pen on a zero-length segment.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WidePenOnZeroLengthSegment_DrawsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Pen(1, 0x03, RedReference), Select(1), Points(PolylineType, 0x04, 0x04, 0x04, 0x04)), cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Scales the pen width with the map and falls back to a thin line when it shrinks below one pixel.</summary>
    /// <param name="viewport">The viewport extent, with a window extent of four.</param>
    /// <param name="y">The logical row of the line.</param>
    /// <param name="center">The device row of the line.</param>
    /// <param name="expectedThick">Whether the stroke is more than one pixel wide.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x08, 0x03, 0x06, true)]
    [Arguments(1, 0x0C, 0x03, false)]
    public async Task Decode_ScaledPen_FollowsTheDeviceWidth(int viewport, int y, int center, bool expectedThick, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Pen(1, 0x02, RedReference),
                Select(1),
                Record(SetMapModeType, 0x08),
                Signed(SetWindowExtentType, 0x04, 0x04),
                Signed(SetViewportExtentType, viewport, viewport),
                Points(PolylineType, viewport == 1 ? 0x08 : 0x02, y, viewport == 1 ? 0x28 : 0x06, y)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x08, center)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x08, center - 1) == Red).IsEqualTo(expectedThick);
    }

    /// <summary>Strokes the closing edge of a polygon with the pen and skips the stroke for a null pen.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Polygon_StrokesTheClosingEdge(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(Brush(1, RedReference), Select(1), Points(PolygonType, 0x02, 0x02, 0x09, 0x02, 0x09, 0x09)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(Black);
        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(Black);
    }

    /// <summary>Fills nothing for a contour with fewer than three vertices.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TwoVertexPolygon_FillsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(Brush(1, RedReference), Select(Stock | 0x08), Select(1), Points(PolygonType, 0x02, 0x02, 0x09, 0x09)),
            cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Strokes a single vertex path as nothing.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SingleVertexPolyline_DrawsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Points(PolylineType, 0x04, 0x04)), cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Paints nothing when the clip rectangle is empty.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_EmptyClip_PaintsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(1),
                Signed(IntersectClipType, 0x03, 0x03, 0x03, 0x03),
                Rectangle(0, 0, 0x0A, 0x0A),
                Signed(MoveToType, 0, 0x05),
                Signed(LineToType, 0x0A, 0x05)),
            cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Draws one-pixel lines in every direction and steepness, leaving out the final pixel.</summary>
    /// <param name="fromX">The first column.</param>
    /// <param name="fromY">The first row.</param>
    /// <param name="toX">The last column.</param>
    /// <param name="toY">The last row.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 1, 0x09, 1)]
    [Arguments(0x09, 1, 1, 1)]
    [Arguments(1, 1, 0x09, 0x05)]
    [Arguments(0x09, 0x05, 1, 1)]
    [Arguments(1, 0x09, 0x05, 1)]
    [Arguments(0x05, 1, 1, 0x09)]
    [Arguments(0x05, 1, 0x05, 0x09)]
    [Arguments(1, 1, 0x05, 0x05)]
    public async Task Decode_Line_DrawsFromStartToJustBeforeEnd(int fromX, int fromY, int toX, int toY, CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Signed(MoveToType, fromX, fromY), Signed(LineToType, toX, toY)), cancellationToken);

        await Assert.That(Pixel(pixels, fromX, fromY)).IsEqualTo(Black);
        await Assert.That(Pixel(pixels, toX, toY)).IsEqualTo(0U);
        await Assert.That(pixels.Count(static pixel => pixel == Black)).IsGreaterThan(0x03);
    }

    /// <summary>Clips lines that leave the page and omits lines that never enter it.</summary>
    /// <param name="fromX">The first column.</param>
    /// <param name="fromY">The first row.</param>
    /// <param name="toX">The last column.</param>
    /// <param name="toY">The last row.</param>
    /// <param name="visible">Whether any pixel is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-0x05, 0x05, 0x08, 0x05, true)]
    [Arguments(0x05, 0x05, 0x40, 0x05, true)]
    [Arguments(0x05, -0x05, 0x05, 0x08, true)]
    [Arguments(0x05, 0x05, 0x05, 0x40, true)]
    [Arguments(1, -0x03, 0x08, -0x03, false)]
    [Arguments(1, 0x14, 0x08, 0x14, false)]
    [Arguments(-0x03, 1, -0x03, 0x08, false)]
    [Arguments(0x14, 1, 0x14, 0x08, false)]
    [Arguments(-0x08, 1, -0x02, 0x08, false)]
    [Arguments(0x20, 1, 0x30, 0x08, false)]
    [Arguments(1, -0x08, 0x08, -0x02, false)]
    [Arguments(1, 0x20, 0x08, 0x30, false)]
    [Arguments(-0x05, -0x03, 0x30, 0x40, true)]
    [Arguments(0x30, 0x40, -0x05, -0x03, true)]
    public async Task Decode_LineLeavingThePage_IsClipped(int fromX, int fromY, int toX, int toY, bool visible, CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Signed(MoveToType, fromX, fromY), Signed(LineToType, toX, toY)), cancellationToken);

        await Assert.That(pixels.Contains(Black)).IsEqualTo(visible);
    }

    /// <summary>Includes the last visible pixel when the end of the line lies outside the page.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LineEndingOutsideThePage_PaintsTheLastColumn(CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Signed(MoveToType, 0x02, 0x05), Signed(LineToType, 0x40, 0x05)), cancellationToken);

        await Assert.That(Pixel(pixels, Width - 1, 0x05)).IsEqualTo(Black);
    }
}
