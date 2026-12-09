// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks pen and brush creation, selection, stock objects and handle reuse.</summary>
public sealed class EmfObjectTests
{
    /// <summary>The stock null pen selection.</summary>
    private const uint NullPen = Stock | 0x08;

    /// <summary>The pen style value of a null pen.</summary>
    private const uint NullPenStyle = 0x05;

    /// <summary>The pen style value of a dashed pen.</summary>
    private const uint DashedPenStyle = 0x01;

    /// <summary>The brush style value of a null brush.</summary>
    private const uint NullBrushStyle = 0x01;

    /// <summary>The brush style value of a hatched brush.</summary>
    private const uint HatchedBrushStyle = 0x02;

    /// <summary>Fills a rectangle with each stock brush.</summary>
    /// <param name="stock">The stock object number.</param>
    /// <param name="expected">The expected pixel, or zero when nothing is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x00U, 0xFFFFFFFFU)]
    [Arguments(0x01U, 0xFFC0C0C0U)]
    [Arguments(0x02U, 0xFF808080U)]
    [Arguments(0x03U, 0xFF404040U)]
    [Arguments(0x04U, 0xFF000000U)]
    [Arguments(0x05U, 0U)]
    public async Task Decode_StockBrush_FillsWithItsColor(uint stock, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Select(NullPen), Select(Stock | stock), Rectangle(1, 1, 0x05, 0x05)), cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(expected);
    }

    /// <summary>Strokes a line with each stock pen.</summary>
    /// <param name="stock">The stock object number.</param>
    /// <param name="expected">The expected pixel, or zero when nothing is painted.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x06U, 0xFFFFFFFFU)]
    [Arguments(0x07U, 0xFF000000U)]
    [Arguments(0x08U, 0U)]
    public async Task Decode_StockPen_StrokesWithItsColor(uint stock, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Select(Stock | stock), Points(PolylineType, 1, 0x05, 0x08, 0x05)), cancellationToken);

        await Assert.That(Pixel(pixels, 0x03, 0x05)).IsEqualTo(expected);
    }

    /// <summary>Refuses a stock object that is not a pen or a brush.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnsupportedStockObject_ThrowsNotSupported(CancellationToken cancellationToken) =>
        await Assert.That(() => Render(Create(Select(Stock | 0x09)), cancellationToken)).Throws<NotSupportedException>();

    /// <summary>Draws with a created pen of each supported width and a null pen.</summary>
    /// <param name="width">The pen width.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x03)]
    public async Task Decode_SolidPen_StrokesLine(int width, CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Pen(1, width, BlueReference), Select(1), Points(PolylineType, 0x02, 0x05, 0x09, 0x05)), cancellationToken);

        await Assert.That(Pixel(pixels, 0x04, 0x05)).IsEqualTo(Blue);
        await Assert.That(Pixel(pixels, 0x0A, 0x05)).IsEqualTo(0U);
    }

    /// <summary>Draws nothing with a created null pen.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CreatedNullPen_StrokesNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(Record(CreatePenType, 1, NullPenStyle, 0x03, 0, BlueReference), Select(1), Points(PolylineType, 0x02, 0x05, 0x09, 0x05)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x04, 0x05)).IsEqualTo(0U);
    }

    /// <summary>Refuses pens that are dashed or have a negative width, and records that are cut short.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnsupportedPen_ThrowsTheMatchingException(CancellationToken cancellationToken)
    {
        var dashed = Create(Record(CreatePenType, 1, DashedPenStyle, 1, 0, BlueReference));
        var negative = Create(Record(CreatePenType, 1, 0, uint.MaxValue, 0, BlueReference));
        var truncated = Create(Record(CreatePenType, 1, 0, 1));

        await Assert.That(() => Render(dashed, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(() => Render(negative, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => Render(truncated, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Draws nothing with a created null brush.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CreatedNullBrush_FillsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(Record(CreateBrushType, 1, NullBrushStyle, GreenReference, 0), Select(NullPen), Select(1), Rectangle(1, 1, 0x05, 0x05)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(0U);
    }

    /// <summary>Refuses hatched brushes and brush records that are cut short.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnsupportedBrush_ThrowsTheMatchingException(CancellationToken cancellationToken)
    {
        var hatched = Create(Record(CreateBrushType, 1, HatchedBrushStyle, GreenReference, 0));
        var truncated = Create(Record(CreateBrushType, 1, 0, GreenReference));

        await Assert.That(() => Render(hatched, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(() => Render(truncated, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses handles that are reserved, outside the table or empty.</summary>
    /// <param name="handle">The handle to select.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(0x05U)]
    [Arguments(0x10U)]
    [Arguments(0x7FU)]
    public async Task Decode_SelectUnusableHandle_ThrowsInvalidData(uint handle, CancellationToken cancellationToken) =>
        await Assert.That(() => Render(Create(Select(handle)), cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Refuses creating a second object on a live handle and allows reuse after deletion.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HandleReuse_RequiresDeletion(CancellationToken cancellationToken)
    {
        var reused = Create(Brush(1, RedReference), Brush(1, GreenReference));
        var afterDelete = Create(
            Brush(1, RedReference),
            Record(DeleteType, 1),
            Brush(1, GreenReference),
            Select(NullPen),
            Select(1),
            Rectangle(1, 1, 0x05, 0x05));

        await Assert.That(() => Render(reused, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(Pixel(Render(afterDelete, cancellationToken), 0x02, 0x02)).IsEqualTo(Green);
    }

    /// <summary>Refuses selecting or deleting a handle after it was deleted, and deleting reserved handles.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DeletedHandle_CannotBeSelected(CancellationToken cancellationToken)
    {
        var selected = Create(Brush(1, RedReference), Record(DeleteType, 1), Select(1));
        var reserved = Create(Record(DeleteType, 0));
        var outside = Create(Record(DeleteType, 0x40));

        await Assert.That(() => Render(selected, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => Render(reserved, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => Render(outside, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Uses a handle table larger than the stack reservation.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LargeHandleTable_RentsTheTable(CancellationToken cancellationToken)
    {
        const int Handles = 0x100;
        const uint Last = Handles - 1;
        var pixels = Render(
            Create(Handles, Brush(Last, RedReference), Select(NullPen), Select(Last), Rectangle(1, 1, 0x05, 0x05)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(Red);
    }
}
