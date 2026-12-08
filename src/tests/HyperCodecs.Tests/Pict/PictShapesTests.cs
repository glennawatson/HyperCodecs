// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.Pict.PictTestFile;

namespace HyperCodecs.Tests.Pict;

/// <summary>Checks the rectangle, rounded rectangle, oval and region operations.</summary>
public sealed class PictShapesTests
{
    /// <summary>The width and height of the sample picture.</summary>
    private const int Side = 0x08;

    /// <summary>A pen mode other than patCopy.</summary>
    private const int NotCopyMode = 0x09;

    /// <summary>The number of pixels on the border of a five-pixel square.</summary>
    private const int BorderOfFive = 0x10;

    /// <summary>The number of pixels in a five-pixel square.</summary>
    private const int FiveSquare = 0x19;

    /// <summary>The number of pixels in the sample picture.</summary>
    private const int AllPixels = Side * Side;

    /// <summary>The number of pixels on a two-pixel border of the sample picture.</summary>
    private const int TwoPixelBorder = 0x30;

    /// <summary>The pixel produced by inverting white.</summary>
    private const uint InvertedWhite = 0xFF000000;

    /// <summary>The pixel produced by inverting red.</summary>
    private const uint InvertedRed = 0xFFFFFF00;

    /// <summary>The checker pattern with its top-left pixel set.</summary>
    private const ulong Checker = 0xAA55AA55AA55AA55;

    /// <summary>Frames a rectangle with the one-pixel default pen.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FrameRectangle_DrawsOnlyTheBorder(CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Colors(), Shape(FrameRectangle, 1, 1, 0x06, 0x06)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(BorderOfFive);
        await Assert.That(At(pixels, Side, 1, 0x03)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, Side, 0x03, 0x03)).IsEqualTo(WhitePixel);
    }

    /// <summary>Frames a rectangle with a thicker pen, including a pen thicker than the rectangle.</summary>
    /// <param name="penSize">The pen width and height.</param>
    /// <param name="side">The rectangle width and height.</param>
    /// <param name="expected">The number of painted pixels.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, Side, TwoPixelBorder)]
    [Arguments(0x02, 0x02, 0x04)]
    public async Task Decode_FrameWithThickPen_ShrinksTheInterior(int penSize, int side, int expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Colors(), PenSize(penSize, penSize), Shape(FrameRectangle, 0, 0, side, side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(expected);
    }

    /// <summary>Draws nothing for a frame when the pen has no width or height.</summary>
    /// <param name="vertical">The pen height.</param>
    /// <param name="horizontal">The pen width.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 0)]
    public async Task Decode_FrameWithEmptyPen_DrawsNothing(int vertical, int horizontal, CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), PenSize(vertical, horizontal), Shape(FrameRectangle, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(0);
    }

    /// <summary>Paints, erases and fills a rectangle with the default and the changed patterns.</summary>
    /// <param name="code">The verb operation code.</param>
    /// <param name="pattern">The pattern operation code to change first, or zero.</param>
    /// <param name="bits">The pattern to set.</param>
    /// <param name="expected">The color of the painted rectangle.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PaintRectangle, 0, 0UL, RedPixel)]
    [Arguments(EraseRectangle, 0, 0UL, GreenPixel)]
    [Arguments(FillRectangle, 0, 0UL, RedPixel)]
    [Arguments(PaintRectangle, PenPatternCode, 0UL, GreenPixel)]
    [Arguments(EraseRectangle, BackgroundPatternCode, ulong.MaxValue, RedPixel)]
    [Arguments(FillRectangle, FillPatternCode, 0UL, GreenPixel)]
    public async Task Decode_SolidVerbs_UseTheMatchingPattern(int code, int pattern, ulong bits, uint expected, CancellationToken cancellationToken)
    {
        var change = pattern == 0 ? Operation(0) : Operation(pattern, Pattern(bits));
        var pixels = Render(Picture(Square(Side), Colors(), change, Shape(code, 1, 1, 0x06, 0x06)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(FiveSquare);
        await Assert.That(At(pixels, Side, 0x03, 0x03)).IsEqualTo(expected);
    }

    /// <summary>Paints a repeating pattern pixel by pixel.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CheckerPattern_AlternatesForegroundAndBackground(CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Colors(), Operation(PenPatternCode, Pattern(Checker)), Shape(PaintRectangle, 0, 0, 0x02, 0x02)), cancellationToken);

        await Assert.That(At(pixels, Side, 0, 0)).IsEqualTo(RedPixel);
        await Assert.That(At(pixels, Side, 1, 0)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, Side, 0, 1)).IsEqualTo(GreenPixel);
        await Assert.That(At(pixels, Side, 1, 1)).IsEqualTo(RedPixel);
    }

    /// <summary>Inverts the colors inside a rectangle while keeping alpha.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvertRectangle_InvertsTheRedGreenBlueSamples(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Picture(Square(Side), Colors(), Shape(PaintRectangle, 0, 0, 0x02, 0x02), Shape(InvertRectangle, 0, 0, 1, 0x04)),
            cancellationToken);

        await Assert.That(At(pixels, Side, 0, 0)).IsEqualTo(InvertedRed);
        await Assert.That(At(pixels, Side, 0x03, 0)).IsEqualTo(InvertedWhite);
        await Assert.That(At(pixels, Side, 0, 1)).IsEqualTo(RedPixel);
    }

    /// <summary>Reuses the previous rectangle, rounded rectangle, oval and region for same-bounds operations.</summary>
    /// <param name="family">The offset of the shape family.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(RoundFamilyOffset)]
    [Arguments(OvalFamilyOffset)]
    [Arguments(RegionFamilyOffset)]
    public async Task Decode_SameBounds_RepeatsThePreviousGeometry(int family, CancellationToken cancellationToken)
    {
        var first = family == RegionFamilyOffset ? Operation(PaintRectangle + family, Region(0, 0, Side, Side)) : Shape(PaintRectangle + family, 0, 0, Side, Side);
        var again = Operation(EraseRectangle + family + SameBounds);
        var pixels = Render(Picture(Square(Side), Colors(), first, again), cancellationToken);

        await Assert.That(At(pixels, Side, 0x04, 0x04)).IsEqualTo(GreenPixel);
    }

    /// <summary>Draws nothing for a same-bounds operation before any geometry was given.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SameBoundsWithoutGeometry_DrawsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Operation(PaintRectangle + SameBounds)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(0);
    }

    /// <summary>Skips the geometry of reserved verbs in every shape family.</summary>
    /// <param name="code">The reserved operation code.</param>
    /// <param name="withGeometry">Whether the operation carries geometry.</param>
    /// <param name="region">Whether the geometry is a region.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x35, true, false)]
    [Arguments(0x3D, false, false)]
    [Arguments(0x45, true, false)]
    [Arguments(0x55, true, false)]
    [Arguments(0x85, true, true)]
    [Arguments(0x8D, false, true)]
    public async Task Decode_ReservedVerb_SkipsItsGeometry(int code, bool withGeometry, bool region, CancellationToken cancellationToken)
    {
        var operation = ReservedOperation(code, withGeometry, region);
        var pixels = Render(Picture(Square(Side), operation, Shape(PaintRectangle, 0, 0, 1, 1)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(1);
    }

    /// <summary>Cuts the corners of rounded rectangles and ovals.</summary>
    /// <param name="code">The paint operation code of the family.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PaintRectangle + RoundFamilyOffset)]
    [Arguments(PaintRectangle + OvalFamilyOffset)]
    public async Task Decode_RoundedShape_LeavesTheCornersUntouched(int code, CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Colors(), Operation(OvalSizeCode, Words(0x04, 0x04)), Shape(code, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(At(pixels, Side, 0, 0)).IsEqualTo(WhitePixel);
        await Assert.That(At(pixels, Side, 0x04, 0x04)).IsEqualTo(RedPixel);
        await Assert.That(Changed(pixels)).IsLessThan(AllPixels);
    }

    /// <summary>Frames rounded rectangles with a corner size that is zero on one axis or larger than the shape.</summary>
    /// <param name="vertical">The corner height.</param>
    /// <param name="horizontal">The corner width.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x04, 0)]
    [Arguments(0, 0x04)]
    [Arguments(0x40, 0x40)]
    [Arguments(0x04, 0x04)]
    public async Task Decode_FrameRoundedRectangle_DrawsTheOutline(int vertical, int horizontal, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Picture(Square(Side), Colors(), Operation(OvalSizeCode, Words(vertical, horizontal)), Shape(FrameRectangle + RoundFamilyOffset, 0, 0, Side, Side)),
            cancellationToken);

        await Assert.That(Changed(pixels)).IsGreaterThan(0);
        await Assert.That(At(pixels, Side, 0x04, 0x04)).IsEqualTo(WhitePixel);
    }

    /// <summary>Paints a region held as its bounds.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PaintRegion_FillsTheBounds(CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Colors(), Operation(PaintRectangle + RegionFamilyOffset, Region(1, 1, 0x06, 0x06))), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(FiveSquare);
    }

    /// <summary>Refuses a frame or paint when the pen mode is not patCopy and ignores it for the other verbs.</summary>
    /// <param name="code">The verb operation code.</param>
    /// <param name="supported">Whether the verb ignores the pen mode.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FrameRectangle, false)]
    [Arguments(PaintRectangle, false)]
    [Arguments(EraseRectangle, true)]
    [Arguments(InvertRectangle, true)]
    [Arguments(FillRectangle, true)]
    public async Task Decode_PenModeOtherThanCopy_AffectsOnlyFrameAndPaint(int code, bool supported, CancellationToken cancellationToken)
    {
        var picture = Picture(Square(Side), Colors(), Operation(PenModeCode, Words(NotCopyMode)), Shape(code, 0, 0, Side, Side));

        if (supported)
        {
            await Assert.That(Changed(Render(picture, cancellationToken))).IsEqualTo(AllPixels);
        }
        else
        {
            await Assert.That(() => Render(picture, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Limits painting to the clip and to nothing for an empty clip.</summary>
    /// <param name="clip">The clip bounds.</param>
    /// <param name="expected">The number of painted pixels.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new[] { 1, 1, 0x06, 0x06 }, FiveSquare)]
    [Arguments(new[] { 0x02, 0x02, 0x02, 0x02 }, 0)]
    public async Task Decode_Clip_LimitsPainting(int[] clip, int expected, CancellationToken cancellationToken)
    {
        var pixels = Render(Picture(Square(Side), Clip(clip), Shape(PaintRectangle, 0, 0, Side, Side)), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(expected);
    }

    /// <summary>Refuses clips whose region size is too small or odd, and refuses regions with runs.</summary>
    /// <param name="size">The declared region size.</param>
    /// <param name="extra">The number of bytes after the bounds.</param>
    /// <param name="notSupported">Whether the refusal is a not-supported error.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x08, 0, false)]
    [Arguments(0x0B, 0, false)]
    [Arguments(0x0C, 0x02, true)]
    public async Task Decode_ClipRegion_MustBeARectangle(int size, int extra, bool notSupported, CancellationToken cancellationToken)
    {
        var clip = Operation(ClipCode, [.. Words(size), .. Words(0, 0, Side, Side), .. new byte[extra]]);
        var picture = Picture(Square(Side), clip);

        if (notSupported)
        {
            await Assert.That(() => Render(picture, cancellationToken)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Render(picture, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Refuses a region with runs whose data is cut short.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NonRectangularRegionCutShort_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var clip = Operation(ClipCode, [.. Words(0x40), .. Words(0, 0, Side, Side)]);

        await Assert.That(() => Render(Picture(Square(Side), clip), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Paints shapes in a version 1 picture.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VersionOnePaintRectangle_PaintsTheBounds(CancellationToken cancellationToken)
    {
        var pixels = Render(PictureOne(Square(Side), OperationOne(PaintRectangle, Words(1, 1, 0x06, 0x06))), cancellationToken);

        await Assert.That(Changed(pixels)).IsEqualTo(FiveSquare);
        await Assert.That(At(pixels, Side, 0x03, 0x03)).IsEqualTo(BlackPixel);
    }

    /// <summary>Builds a reserved operation with no geometry, a rectangle or a region.</summary>
    /// <param name="code">The reserved operation code.</param>
    /// <param name="withGeometry">Whether the operation carries geometry.</param>
    /// <param name="region">Whether the geometry is a region.</param>
    /// <returns>The operation.</returns>
    private static byte[] ReservedOperation(int code, bool withGeometry, bool region)
    {
        if (!withGeometry)
        {
            return Operation(code);
        }

        return region ? Operation(code, Region(1, 1, 0x02, 0x02)) : Shape(code, 1, 1, 0x02, 0x02);
    }

    /// <summary>Sets the foreground and background to red and green.</summary>
    /// <returns>The operations.</returns>
    private static byte[] Colors() =>
    [
        .. Color(RedGreenBlueForegroundCode, 0xFF, 0, 0),
        .. Color(RedGreenBlueBackgroundCode, 0, 0xFF, 0),
    ];
}
