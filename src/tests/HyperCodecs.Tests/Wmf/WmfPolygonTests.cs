// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the polygon and polyline records.</summary>
public sealed class WmfPolygonTests
{
    /// <summary>The width and height of the page used by the star tests.</summary>
    private const int StarPage = 0x10;

    /// <summary>The number of points on each side of the large ring.</summary>
    private const int RingSide = 0x0A;

    /// <summary>The left and top edge of the square.</summary>
    private const int Near = 0x01;

    /// <summary>The right and bottom edge of the square.</summary>
    private const int Far = 0x05;

    /// <summary>The first pixel inside the square.</summary>
    private const int Inside = 0x03;

    /// <summary>The center of the star.</summary>
    private const int StarCenter = 0x08;

    /// <summary>The offset of the large ring from the page edge.</summary>
    private const int RingOffset = 0x02;

    /// <summary>The number of points in the large ring.</summary>
    private const int RingPoints = RingSide * 0x04;

    /// <summary>The coordinate that places a point far above or left of the page.</summary>
    private const int BeyondStart = -0x08;

    /// <summary>The coordinate that places a point far below or right of the page.</summary>
    private const int BeyondEnd = 0x10;

    /// <summary>Fills and outlines a square.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Polygon_FillsAndOutlinesTheSquare(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Square(Polygon)), cancellationToken);

        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, Near, Near)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, Side - 1, Side - 1)).IsEqualTo(0U);
    }

    /// <summary>Draws a polygon with only a fill or only an outline.</summary>
    /// <param name="nullPen">Whether the pen is the null pen.</param>
    /// <param name="expectedInside">The expected interior pixel.</param>
    /// <param name="expectedCorner">The expected pixel at the first vertex.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, WhitePixel, WhitePixel)]
    [Arguments(false, 0U, BlackPixel)]
    public async Task Render_PolygonWithOneNullTool_DrawsTheOther(bool nullPen, uint expectedInside, uint expectedCorner, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SelectObject, nullPen ? NullPen : NullBrush), Square(Polygon)), cancellationToken);

        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(expectedInside);
        await Assert.That(At(pixels, Near, Near)).IsEqualTo(expectedCorner);
    }

    /// <summary>Strokes an open polyline without filling it.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_Polyline_StrokesWithoutFilling(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Square(Polyline)), cancellationToken);

        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(0U);
        await Assert.That(At(pixels, Near, Near)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, Far - 1, Near)).IsEqualTo(BlackPixel);
    }

    /// <summary>Paints nothing for a polyline with too few points or an empty clip.</summary>
    /// <param name="function">The polygon or polyline function.</param>
    /// <param name="pointCount">The number of vertices.</param>
    /// <param name="emptyClip">Whether to empty the clipping rectangle first.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Polyline, 0, false)]
    [Arguments(Polyline, 1, false)]
    [Arguments(Polygon, 1, false)]
    [Arguments(Polygon, 0x04, true)]
    public async Task Render_DegenerateOrClippedAway_PaintsNothing(ushort function, int pointCount, bool emptyClip, CancellationToken cancellationToken)
    {
        var coordinates = new int[pointCount * 0x02];
        for (var index = 0; index < coordinates.Length; index++)
        {
            coordinates[index] = (index / 0x02) + 1;
        }

        var clip = emptyClip ? Shape(IntersectClip, 1, 1, 1, 1) : Record(Save);
        var pixels = Render(Simple(clip, Points(function, coordinates)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Fills the center of a star with the winding rule but not with the alternate rule.</summary>
    /// <param name="mode">The polygon fill mode.</param>
    /// <param name="expected">The expected pixel at the center.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x01, 0U)]
    [Arguments(0x02, WhitePixel)]
    public async Task Render_StarWithFillMode_FollowsTheRule(int mode, uint expected, CancellationToken cancellationToken)
    {
        var file = Create(
            0x04,
            WindowExtent(StarPage, StarPage),
            Record(SelectObject, NullPen),
            Record(SetFillMode, mode),
            Points(Polygon, StarCenter, 0, 0x0C, 0x0F, 1, 0x06, 0x0F, 0x06, 0x03, 0x0F));
        var pixels = Render(file, StarPage, StarPage, cancellationToken);

        await Assert.That(At(pixels, StarCenter, StarCenter, StarPage)).IsEqualTo(expected);
        await Assert.That(At(pixels, StarCenter, 0x02, StarPage)).IsEqualTo(WhitePixel);
    }

    /// <summary>Fills and outlines a polygon with more points than fit in the local scratch space.</summary>
    /// <param name="function">The polygon or polyline function.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Polygon)]
    [Arguments(Polyline)]
    public async Task Render_LargeRing_UsesRentedStorage(ushort function, CancellationToken cancellationToken)
    {
        var file = Create(0x04, WindowExtent(StarPage, StarPage), Points(function, Ring()));
        var pixels = Render(file, StarPage, StarPage, cancellationToken);

        await Assert.That(At(pixels, RingOffset, RingOffset, StarPage)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, RingSide / 0x02, RingSide / 0x02, StarPage)).IsEqualTo(function == Polygon ? WhitePixel : 0U);
        await Assert.That(At(pixels, 0, 0, StarPage)).IsEqualTo(0U);
    }

    /// <summary>Draws nothing for a polygon that lies wholly above, below, left or right of the page.</summary>
    /// <param name="shift">The coordinate offset applied to both axes of the square.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BeyondStart)]
    [Arguments(BeyondEnd)]
    public async Task Render_PolygonBeyondThePage_PaintsNothing(int shift, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Points(Polygon, shift, shift, shift + Far, shift, shift + Far, shift + Far, shift, shift + Far)), cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Fills only the part of a polygon inside the page.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_PolygonLargerThanThePage_FillsThePage(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SelectObject, NullPen),
                Points(Polygon, BeyondStart, BeyondStart, BeyondEnd, BeyondStart, BeyondEnd, BeyondEnd, BeyondStart, BeyondEnd)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(Side * Side);
    }

    /// <summary>Refuses a point array whose count does not match its payload.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("no-count")]
    [Arguments("too-few")]
    [Arguments("too-many")]
    public async Task Render_DamagedPointArray_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var record = kind switch
        {
            "no-count" => Record(Polygon),
            "too-few" => Record(Polygon, 0x03, 1, 1, 0x02, 0x02),
            _ => Record(Polygon, 1, 1, 1, 0x02, 0x02),
        };

        await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds the square used by the small polygon tests.</summary>
    /// <param name="function">The polygon or polyline function.</param>
    /// <returns>The record.</returns>
    private static byte[] Square(ushort function) => Points(function, Near, Near, Far, Near, Far, Far, Near, Far);

    /// <summary>Builds the coordinates of a ring of points around a square.</summary>
    /// <returns>The x and y coordinate of each point.</returns>
    private static int[] Ring()
    {
        var points = new int[RingPoints * 0x02];
        var index = 0;
        for (var step = 0; step < RingSide; step++)
        {
            Place(points, ref index, RingOffset + step, RingOffset);
        }

        for (var step = 0; step < RingSide; step++)
        {
            Place(points, ref index, RingOffset + RingSide, RingOffset + step);
        }

        for (var step = 0; step < RingSide; step++)
        {
            Place(points, ref index, RingOffset + RingSide - step, RingOffset + RingSide);
        }

        for (var step = 0; step < RingSide; step++)
        {
            Place(points, ref index, RingOffset, RingOffset + RingSide - step);
        }

        return points;
    }

    /// <summary>Stores one point and advances the write position.</summary>
    /// <param name="points">The coordinate storage.</param>
    /// <param name="index">The write position.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    private static void Place(int[] points, ref int index, int x, int y)
    {
        points[index] = x;
        index++;
        points[index] = y;
        index++;
    }
}
