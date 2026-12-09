// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Wmf.WmfTestFile;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the pen, brush and stock object records and the object table.</summary>
public sealed class WmfObjectsTests
{
    /// <summary>The left and top edge of the sample rectangle.</summary>
    private const int Near = 0x01;

    /// <summary>The right and bottom edge of the sample rectangle.</summary>
    private const int Far = 0x05;

    /// <summary>The first pixel of the interior of the sample rectangle.</summary>
    private const int Inside = 0x02;

    /// <summary>The pixel of the light gray stock brush.</summary>
    private const uint LightGrayPixel = 0xFFC0C0C0;

    /// <summary>The pixel of the gray stock brush.</summary>
    private const uint GrayPixel = 0xFF808080;

    /// <summary>The pixel of the dark gray stock brush.</summary>
    private const uint DarkGrayPixel = 0xFF404040;

    /// <summary>The ColorRef with a nonzero reserved byte.</summary>
    private const int ReservedColor = 0x01000000;

    /// <summary>The style of a dashed pen.</summary>
    private const int DashedPen = 0x01;

    /// <summary>The style of a null pen.</summary>
    private const int NullPenStyle = 0x05;

    /// <summary>The style of a hatched brush.</summary>
    private const int HatchedBrush = 0x02;

    /// <summary>The style of a null brush.</summary>
    private const int NullBrushStyle = 0x01;

    /// <summary>The first stock handle that is not a brush or a pen.</summary>
    private const int UnsupportedStock = 0x8009;

    /// <summary>Selects each stock brush to fill the interior of a rectangle without an outline.</summary>
    /// <param name="handle">The stock handle.</param>
    /// <param name="expected">The expected interior pixel.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x8000, WhitePixel)]
    [Arguments(0x8001, LightGrayPixel)]
    [Arguments(0x8002, GrayPixel)]
    [Arguments(0x8003, DarkGrayPixel)]
    [Arguments(0x8004, BlackPixel)]
    [Arguments(NullBrush, 0U)]
    public async Task Render_StockBrush_FillsWithItsColor(int handle, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SelectObject, NullPen), Record(SelectObject, handle), Shape(Rectangle, Near, Near, Far, Far)), cancellationToken);

        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(expected);
    }

    /// <summary>Selects each stock pen to outline a rectangle without a fill.</summary>
    /// <param name="handle">The stock handle.</param>
    /// <param name="expected">The expected outline pixel.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x8006, WhitePixel)]
    [Arguments(0x8007, BlackPixel)]
    [Arguments(NullPen, 0U)]
    public async Task Render_StockPen_OutlinesWithItsColor(int handle, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(SelectObject, NullBrush), Record(SelectObject, handle), Shape(Rectangle, Near, Near, Far, Far)), cancellationToken);

        await Assert.That(At(pixels, Near, Near)).IsEqualTo(expected);
    }

    /// <summary>Refuses a stock handle that is neither a pen nor a brush.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_UnsupportedStockObject_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = Simple(Record(SelectObject, UnsupportedStock));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Selects created solid and null pens and brushes.</summary>
    /// <param name="width">The pen width.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task Render_SolidPenAndBrush_DrawWithTheirColors(int width, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Pen(0, width, RedColor),
                Brush(0, BlueColor),
                Record(SelectObject, 0),
                Record(SelectObject, 1),
                Shape(Rectangle, Near, Near, Far, Far)),
            cancellationToken);

        await Assert.That(At(pixels, Near, Near)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(BluePixel);
    }

    /// <summary>Selects a created null pen and a created null brush.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_NullPenAndBrushObjects_PaintNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Pen(NullPenStyle, 0x07, RedColor),
                Brush(NullBrushStyle, RedColor),
                Record(SelectObject, 0),
                Record(SelectObject, 1),
                Shape(Rectangle, Near, Near, Far, Far)),
            cancellationToken);

        await Assert.That(Painted(pixels)).IsEqualTo(0);
    }

    /// <summary>Refuses pens that are dashed or wider than one pixel.</summary>
    /// <param name="style">The pen style.</param>
    /// <param name="width">The pen width.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(DashedPen, 1)]
    [Arguments(0, 0x02)]
    [Arguments(0, -1)]
    public async Task Render_UnsupportedPen_ThrowsNotSupported(int style, int width, CancellationToken cancellationToken)
    {
        var file = Simple(Pen(style, width, RedColor));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses brushes that are hatched or patterned.</summary>
    /// <param name="style">The brush style.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(HatchedBrush)]
    [Arguments(0x03)]
    public async Task Render_UnsupportedBrush_ThrowsNotSupported(int style, CancellationToken cancellationToken)
    {
        var file = Simple(Brush(style, RedColor));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses object records with the wrong operand size or a reserved color byte.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short-pen")]
    [Arguments("short-brush")]
    [Arguments("pen-reserved")]
    [Arguments("brush-reserved")]
    public async Task Render_DamagedObjectRecord_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var record = kind switch
        {
            "short-pen" => Record(CreatePen, 0, 1),
            "short-brush" => Record(CreateBrush, 0),
            "pen-reserved" => Pen(0, 1, ReservedColor),
            _ => Brush(0, ReservedColor),
        };

        await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reuses the lowest freed slot and skips slots that are still in use.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_DeletedObject_FreesTheLowestSlot(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Page(
                0x02,
                Pen(0, 1, RedColor),
                Brush(0, GreenColor),
                Record(DeleteObject, 0),
                Brush(0, BlueColor),
                Record(SelectObject, 0),
                Record(SelectObject, 1),
                Shape(Rectangle, Near, Near, Far, Far)),
            cancellationToken);

        await Assert.That(At(pixels, Near, Near)).IsEqualTo(BlackPixel);
        await Assert.That(At(pixels, Inside, Inside)).IsEqualTo(GreenPixel);
    }

    /// <summary>Refuses a third object when the table holds two and slot zero is free but slot one is not.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_ObjectTableFull_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Page(0x02, Pen(0, 1, RedColor), Brush(0, GreenColor), Record(DeleteObject, 0), Brush(0, BlueColor), Brush(0, RedColor));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses to create an object when the declared table is empty.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_NoObjectSlots_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Page(0, Pen(0, 1, RedColor));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses to select or delete an object that does not exist.</summary>
    /// <param name="function">The select or delete function.</param>
    /// <param name="handle">The object handle.</param>
    /// <param name="deleteFirst">Whether to delete the first object before using the handle.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SelectObject, 0x03, false)]
    [Arguments(DeleteObject, 0x03, false)]
    [Arguments(SelectObject, 0x02, false)]
    [Arguments(SelectObject, 0, true)]
    [Arguments(DeleteObject, 0, true)]
    public async Task Render_UnknownObjectHandle_ThrowsInvalidData(ushort function, int handle, bool deleteFirst, CancellationToken cancellationToken)
    {
        var file = deleteFirst
            ? Page(0x02, Pen(0, 1, RedColor), Record(DeleteObject, 0), Record(function, handle))
            : Page(0x02, Pen(0, 1, RedColor), Record(function, handle));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a file with the default page and the given object table size.</summary>
    /// <param name="objectCount">The declared size of the object table.</param>
    /// <param name="records">The records.</param>
    /// <returns>The file.</returns>
    private static byte[] Page(int objectCount, params byte[][] records) => Create(objectCount, [WindowExtent(Side, Side), .. records]);
}
