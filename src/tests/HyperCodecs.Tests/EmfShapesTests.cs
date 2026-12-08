// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks the box, polygon, polyline and point records.</summary>
public sealed class EmfShapesTests
{
    /// <summary>The number of vertices that outgrow the stack reservation.</summary>
    private const int ManyVertices = 0x50;

    /// <summary>Fills an ellipse and leaves its corners clear, whichever way its bounds are written.</summary>
    /// <param name="left">The first horizontal bound.</param>
    /// <param name="right">The second horizontal bound.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, 0x0A)]
    [Arguments(0x0A, 0x02)]
    public async Task Decode_Ellipse_FillsInsideTheBounds(int left, int right, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(Brush(1, RedReference), Select(Stock | 0x08), Select(1), Signed(EllipseType, left, 0x02, right, 0x08)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x06, 0x05)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(0U);
    }

    /// <summary>Rounds the corners by the recorded corner size, clamped to the box.</summary>
    /// <param name="cornerWidth">The corner ellipse width.</param>
    /// <param name="cornerHeight">The corner ellipse height.</param>
    /// <param name="cornerFilled">Whether the corner pixel is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x06, 0x06, false)]
    [Arguments(0, 0, true)]
    [Arguments(0x64, 0x64, false)]
    [Arguments(-0x05, -0x05, true)]
    public async Task Decode_RoundRectangle_RoundsTheCorners(int cornerWidth, int cornerHeight, bool cornerFilled, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Signed(RoundRectangleType, 1, 1, 0x0B, 0x09, cornerWidth, cornerHeight)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(cornerFilled ? Red : 0U);
    }

    /// <summary>Draws open and closed paths with both coordinate widths.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="compact">Whether the points use sixteen bits.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PolylineType, false)]
    [Arguments(Polyline16Type, true)]
    [Arguments(PolylineToType, false)]
    [Arguments(PolylineTo16Type, true)]
    public async Task Decode_OpenPath_StrokesEachSegment(uint type, bool compact, CancellationToken cancellationToken)
    {
        var points = OpenPath(type, compact);
        var pixels = Render(Create(Signed(MoveToType, 1, 1), points), cancellationToken);

        await Assert.That(Pixel(pixels, 0x04, 1)).IsEqualTo(0xFF000000U);
        await Assert.That(Pixel(pixels, 0x08, 0x04)).IsEqualTo(0xFF000000U);
        await Assert.That(Pixel(pixels, 0x04, 0x04)).IsEqualTo(0U);
    }

    /// <summary>Moves the current position to the end of a path so a following line continues from there.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PolylineTo_MovesTheCurrentPosition(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(Signed(MoveToType, 1, 1), Points(PolylineToType, 0x08, 1), Signed(LineToType, 0x08, 0x08)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x08, 0x04)).IsEqualTo(0xFF000000U);
    }

    /// <summary>Fills closed paths with both coordinate widths.</summary>
    /// <param name="compact">Whether the points use sixteen bits.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_Polygon_FillsTheInterior(bool compact, CancellationToken cancellationToken)
    {
        var polygon = compact
            ? CompactPoints(Polygon16Type, 1, 1, 0x0A, 1, 0x0A, 0x0A, 1, 0x0A)
            : Points(PolygonType, 1, 1, 0x0A, 1, 0x0A, 0x0A, 1, 0x0A);
        var pixels = Render(Create(Brush(1, RedReference), Select(Stock | 0x08), Select(1), polygon), cancellationToken);

        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x0B, 0x05)).IsEqualTo(0U);
    }

    /// <summary>Draws paths with more vertices than the stack reservation holds.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PolygonType)]
    [Arguments(PolylineToType)]
    public async Task Decode_PathWithManyVertices_UsesRentedStorage(uint type, CancellationToken cancellationToken)
    {
        var points = new int[ManyVertices * 0x02];
        for (var index = 0; index < ManyVertices; index++)
        {
            points[index * 0x02] = 1 + (index % 0x0A);
            points[(index * 0x02) + 1] = 1 + (index % 0x07);
        }

        var pixels = Render(Create(Brush(1, RedReference), Select(1), Points(type, points)), cancellationToken);

        await Assert.That(pixels.Length).IsEqualTo(Width * Height);
    }

    /// <summary>Refuses a point array with no points or more points than the record holds.</summary>
    /// <param name="count">The declared count.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(0x03U)]
    [Arguments(uint.MaxValue)]
    public async Task Decode_BadPointCount_ThrowsInvalidData(uint count, CancellationToken cancellationToken)
    {
        var file = Create(Record(PolylineType, 0, 0, 0, 0, count, 1, 1, 0x02, 0x02));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Paints a single pixel only inside the clip, and draws no line with a null pen.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PixelAndLineRecords_RespectClipAndPen(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Signed(IntersectClipType, 0, 0, 0x08, 0x08),
                Record(SetPixelType, 0x04, 0x04, RedReference),
                Record(SetPixelType, 0x0C, 0x04, RedReference),
                Record(SetPixelType, 0xFFFFFFF0, 0x04, RedReference),
                Select(Stock | 0x08),
                Signed(MoveToType, 0, 0x06),
                Signed(LineToType, 0x07, 0x06)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x04, 0x04)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x0C, 0x04)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x03, 0x06)).IsEqualTo(0U);
    }

    /// <summary>Builds an open path of two segments, starting from the corner unless the record continues from the current position.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="compact">Whether the points use sixteen bits.</param>
    /// <returns>The record.</returns>
    private static byte[] OpenPath(uint type, bool compact)
    {
        var fromStart = type is PolylineType or Polyline16Type;
        int[] coordinates = fromStart ? [1, 1, 0x08, 1, 0x08, 0x08] : [0x08, 1, 0x08, 0x08];
        return compact ? CompactPoints(type, [.. coordinates.Select(static value => (short)value)]) : Points(type, coordinates);
    }
}
