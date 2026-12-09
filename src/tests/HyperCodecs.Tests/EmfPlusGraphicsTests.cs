// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfPlusTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks EMF+ playback state: header, objects, fills and compositing.</summary>
public sealed class EmfPlusGraphicsTests
{
    /// <summary>The object table size of the playback state.</summary>
    private const int ObjectCount = 0x40;

    /// <summary>Refuses a header record that is missing, mistyped, mis-sized, mis-signed, unsupported or has no resolution.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="notSupported">Whether the refusal is a not-supported error.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("not-header", false)]
    [Arguments("size", false)]
    [Arguments("signature", false)]
    [Arguments("version", true)]
    [Arguments("zero-x", false)]
    [Arguments("zero-y", false)]
    public async Task Render_DamagedHeader_ThrowsTheMatchingException(string kind, bool notSupported, CancellationToken cancellationToken)
    {
        var header = kind switch
        {
            "not-header" => Record(ClearType, 0, Words(0)),
            "size" => Record(HeaderType, 0, Words(VersionOne, 1, 0x60)),
            "signature" => Record(HeaderType, 0, Words(0x12345001, 1, 0x60, 0x60)),
            "version" => Record(HeaderType, 0, Words(0xDBC01003, 1, 0x60, 0x60)),
            "zero-x" => Record(HeaderType, 0, Words(VersionOne, 1, 0, 0x60)),
            _ => Record(HeaderType, 0, Words(VersionOne, 1, 0x60, 0)),
        };
        var file = Create(Side, Side, Comment(header, Record(EndType)), End());

        if (notSupported)
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Refuses a header or other record that appears after the end marker, and a second header.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RecordOutsideTheLayer_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var afterEnd = Create(Side, Side, Comment(Header(), Record(EndType), Record(ClearType, 0, Words(0))), End());
        var secondHeader = Create(Side, Side, Comment(Header(), Header(), Record(EndType)), End());

        await Assert.That(() => Render(afterEnd, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => Render(secondHeader, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses records that must be empty or a fixed size but are not.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="length">The payload length in bytes.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EndType, 0x04)]
    [Arguments(ClearType, 0)]
    [Arguments(ClearType, 0x08)]
    [Arguments(SetCompositingType, 0x04)]
    [Arguments(SetInterpolationType, 0x04)]
    [Arguments(SetPixelOffsetType, 0x04)]
    public async Task Render_WrongPayloadSize_ThrowsInvalidData(ushort type, int length, CancellationToken cancellationToken)
    {
        var file = Create(Side, Side, Comment(Header(), Record(type, 0, new byte[length]), Record(EndType)), End());

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a record with a bad size field.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short-header")]
    [Arguments("size-too-small")]
    [Arguments("size-too-large")]
    [Arguments("size-unaligned")]
    [Arguments("data-size-mismatch")]
    public async Task Render_DamagedPlusRecord_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var clear = Record(ClearType, 0, Words(0));
        switch (kind)
        {
            case "size-too-small":
            {
                clear[0x04] = 0x04;
                break;
            }

            case "size-too-large":
            {
                clear[0x04] = 0x7C;
                break;
            }

            case "size-unaligned":
            {
                clear[0x04] = 0x0E;
                break;
            }

            case "data-size-mismatch":
            {
                clear[0x08] = 0x05;
                break;
            }

            default:
            {
                clear = clear[..0x08];
                break;
            }
        }

        var closing = kind == "short-header" ? Array.Empty<byte>() : Record(EndType);
        var file = Create(Side, Side, Comment(Header(), clear, closing), End());

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Selects the compositing mode and refuses modes beyond source copy.</summary>
    /// <param name="mode">The compositing mode flag.</param>
    /// <param name="alpha">The fill alpha.</param>
    /// <param name="expected">The pixel after filling over opaque blue.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0x80, 0xFF7F0080U)]
    [Arguments(1, 0x80, 0x800000FFU)]
    [Arguments(1, 0, 0x000000FFU)]
    public async Task Render_CompositingMode_ControlsBlending(int mode, int alpha, uint expected, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(ClearType, 0, Words(BlueArgb)),
                Record(SetCompositingType, (ushort)mode),
                Rectangle(((uint)alpha << 0x18) | 0xFF0000, 0, 0, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(expected);
    }

    /// <summary>Refuses an unknown compositing mode.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_UnknownCompositingMode_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Simple(Record(SetCompositingType, 0x02));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Leaves the output unchanged for a fully transparent fill drawn over it.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_TransparentFill_LeavesTheOutputUnchanged(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Record(ClearType, 0, Words(BlueArgb)), Rectangle(0x00FF0000, 0, 0, 0x04, 0x04)), cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(BluePixel);
    }

    /// <summary>Fills with a defined brush and refuses brushes that are undefined or out of range.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_FillWithBrush_UsesTheDefinedColor(CancellationToken cancellationToken)
    {
        var defined = Render(Simple(SolidBrush(0x03, RedArgb), Fill(0, 0x03, 0, 0, 0x02, 0x02)), cancellationToken);
        var undefined = Simple(Fill(0, 0x03, 0, 0, 0x02, 0x02));
        var outside = Simple(Fill(0, ObjectCount, 0, 0, 0x02, 0x02));

        await Assert.That(Pixel(defined, 0, 0)).IsEqualTo(RedPixel);
        await Assert.That(() => Render(undefined, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => Render(outside, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Fills compressed and floating-point rectangles and an ellipse.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RectangleEncodings_FillTheSameArea(CancellationToken cancellationToken)
    {
        var compressed = Record(FillRectanglesType, SolidColorFlag | CompressedFlag, [.. Words(RedArgb, 1), .. Shorts(1, 1, 0x03, 0x03)]);
        var pixels = Render(Simple(compressed, Ellipse(BlueArgb, 0x04, 0x04, 0x04, 0x04)), cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x04, 0x01)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(BluePixel);
        await Assert.That(Pixel(pixels, 0x04, 0x04)).IsEqualTo(0U);
    }

    /// <summary>Refuses fill records whose header is cut short or whose count disagrees with the payload.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short-rectangles")]
    [Arguments("short-ellipse")]
    [Arguments("count-too-large")]
    [Arguments("count-too-small")]
    [Arguments("ragged")]
    [Arguments("ellipse-empty")]
    public async Task Render_DamagedFill_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var record = kind switch
        {
            "short-rectangles" => Record(FillRectanglesType, SolidColorFlag, Words(RedArgb)),
            "short-ellipse" => Record(FillEllipseType, SolidColorFlag, []),
            "count-too-large" => Record(FillRectanglesType, SolidColorFlag, [.. Words(RedArgb, 0x02), .. Floats(0, 0, 1, 1)]),
            "count-too-small" => Record(FillRectanglesType, SolidColorFlag, [.. Words(RedArgb, 1), .. Floats(0, 0, 1, 1, 0, 0, 1, 1)]),
            "ragged" => Record(FillRectanglesType, SolidColorFlag, [.. Words(RedArgb, 1), .. Floats(0, 0, 1, 1), 0x01, 0, 0, 0]),
            _ => Record(FillEllipseType, SolidColorFlag, Words(RedArgb)),
        };

        await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses rectangles with a coordinate that is not finite.</summary>
    /// <param name="field">The index of the coordinate to damage.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(0x02)]
    [Arguments(0x03)]
    public async Task Render_NonFiniteRectangle_ThrowsInvalidData(int field, CancellationToken cancellationToken)
    {
        var values = new float[] { 0, 0, 1, 1 };
        values[field] = float.PositiveInfinity;

        await Assert.That(() => Render(Simple(Fill(SolidColorFlag, RedArgb, values)), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Skips an empty rectangle without drawing.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EmptyRectangle_DrawsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(Rectangle(RedArgb, 1, 1, 0, 0x02), Rectangle(RedArgb, 1, 1, 0x02, 0)), cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Refuses object definitions that are out of range, truncated, mistyped or unsupported.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="notSupported">Whether the refusal is a not-supported error.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("slot", false)]
    [Arguments("short-brush", false)]
    [Arguments("brush-signature", false)]
    [Arguments("brush-version", true)]
    [Arguments("hatch-brush", true)]
    [Arguments("long-brush", false)]
    [Arguments("pen-object", true)]
    [Arguments("continued", true)]
    public async Task Render_DamagedObject_ThrowsTheMatchingException(string kind, bool notSupported, CancellationToken cancellationToken)
    {
        var record = kind switch
        {
            "slot" => Record(ObjectType, BrushObjectFlag | ObjectCount, Words(VersionOne, 0, RedArgb)),
            "short-brush" => Record(ObjectType, BrushObjectFlag, Words(VersionOne)),
            "brush-signature" => Record(ObjectType, BrushObjectFlag, Words(0x12345001, 0, RedArgb)),
            "brush-version" => Record(ObjectType, BrushObjectFlag, Words(0xDBC01003, 0, RedArgb)),
            "hatch-brush" => Record(ObjectType, BrushObjectFlag, Words(VersionOne, 1, RedArgb)),
            "long-brush" => Record(ObjectType, BrushObjectFlag, Words(VersionOne, 0, RedArgb, 0)),
            "pen-object" => Record(ObjectType, 0x0200, Words(VersionOne, 0, RedArgb)),
            _ => Record(ObjectType, 0x8100, Words(VersionOne, 0, RedArgb)),
        };

        if (notSupported)
        {
            await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Render(Simple(record), cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Replaces a defined brush by a later definition of the same slot.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RedefinedBrush_UsesTheLatestColor(CancellationToken cancellationToken)
    {
        var pixels = Render(Simple(SolidBrush(0x01, RedArgb), SolidBrush(0x01, BlueArgb), Fill(0, 0x01, 0, 0, 0x02, 0x02)), cancellationToken);

        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(BluePixel);
    }

    /// <summary>Refuses a drawing record the decoder does not replay.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_UnsupportedRecord_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var file = Simple(Record(DrawRectanglesType, 0, Words(0)));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }
}
