// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfPlusTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks the EMF+ world and page transform records.</summary>
public sealed class EmfPlusTransformTests
{
    /// <summary>The page unit of pixels.</summary>
    private const int PixelUnit = 0x02;

    /// <summary>The page unit of points.</summary>
    private const int PointUnit = 0x03;

    /// <summary>The page unit of inches.</summary>
    private const int InchUnit = 0x04;

    /// <summary>The page unit of document units.</summary>
    private const int DocumentUnit = 0x05;

    /// <summary>The page unit of millimeters.</summary>
    private const int MillimeterUnit = 0x06;

    /// <summary>The device resolution in the sample header.</summary>
    private const float Resolution = 96;

    /// <summary>The number of points in an inch.</summary>
    private const float PointsPerInch = 72;

    /// <summary>The number of document units in an inch.</summary>
    private const float DocumentUnitsPerInch = 300;

    /// <summary>The number of millimeters in an inch.</summary>
    private const float MillimetersPerInch = 25.4F;

    /// <summary>A value large enough that a product with another overflows single precision.</summary>
    private const float Huge = 3e38F;

    /// <summary>Replaces the world transform by a translation and then resets it.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_SetAndResetWorldTransform_MovesAndRestoresTheDrawing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SetWorldType, 0, Floats(1, 0, 0, 1, 0x02, 0x03)),
                Rectangle(RedArgb, 0, 0, 0x02, 0x02),
                Record(ResetWorldType),
                Rectangle(BlueArgb, 0x05, 0x05, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x03)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 1, 0x03)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(BluePixel);
    }

    /// <summary>Composes a translation, a scale and a matrix before and after the current transform.</summary>
    /// <param name="type">The operation record type.</param>
    /// <param name="flags">The record flags.</param>
    /// <param name="expectedX">The first column of the red square.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TranslateWorldType, (ushort)0, 0x05)]
    [Arguments(TranslateWorldType, AppendFlag, 0x03)]
    [Arguments(ScaleWorldType, (ushort)0, 1)]
    [Arguments(ScaleWorldType, AppendFlag, 0x02)]
    [Arguments(MultiplyWorldType, (ushort)0, 1)]
    [Arguments(MultiplyWorldType, AppendFlag, 0x02)]
    public async Task Render_WorldOperation_ComposesInTheRequestedOrder(ushort type, ushort flags, int expectedX, CancellationToken cancellationToken)
    {
        // The current transform maps x to 2x + 1; the operation translates by (2, 0), or scales or multiplies by two.
        var pixels = Render(
            Simple(
                Record(SetWorldType, 0, Floats(0x02, 0, 0, 1, 1, 0)),
                Record(type, flags, Operand(type)),
                Rectangle(RedArgb, 0, 0, 1, 1)),
            cancellationToken);

        await Assert.That(Pixel(pixels, expectedX, 0)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, expectedX - 1, 0)).IsEqualTo(0U);
    }

    /// <summary>Rotates the drawing and moves it back into view.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_RotateWorldTransform_TurnsTheDrawing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(RotateWorldType, 0, Floats(0x5A)),
                Record(TranslateWorldType, AppendFlag, Floats(0x05, 0)),
                Rectangle(RedArgb, 0, 0, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x03, 0)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x04, 1)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x02, 0)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x05, 0)).IsEqualTo(0U);
    }

    /// <summary>Draws through a mirrored, flipped or sheared matrix.</summary>
    /// <param name="matrix">The horizontal scale, horizontal shear, vertical scale, horizontal offset and vertical offset.</param>
    /// <param name="x">The column of a pixel that must be filled.</param>
    /// <param name="y">The row of a pixel that must be filled.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new float[] { -1, 0, 1, 8, 0 }, 0x07, 0)]
    [Arguments(new float[] { 1, 0, -1, 0, 8 }, 0, 0x07)]
    [Arguments(new float[] { 1, 1, 1, 0, 0 }, 0x02, 1)]
    public async Task Render_NonStandardMatrix_FillsTheMappedPixels(float[] matrix, int x, int y, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SetWorldType, 0, Floats(matrix[0], 0, matrix[1], matrix[2], matrix[0x03], matrix[0x04])),
                Rectangle(RedArgb, 0, 0, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, x, y)).IsEqualTo(RedPixel);
    }

    /// <summary>Converts each page unit and scale to device pixels.</summary>
    /// <param name="unit">The page unit.</param>
    /// <param name="scale">The page scale that yields one pixel per unit.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PixelUnit, 1F)]
    [Arguments(PointUnit, PointsPerInch / Resolution)]
    [Arguments(InchUnit, 1 / Resolution)]
    [Arguments(DocumentUnit, DocumentUnitsPerInch / Resolution)]
    [Arguments(MillimeterUnit, MillimetersPerInch / Resolution)]
    public async Task Render_PageTransform_ConvertsUnitsToPixels(int unit, float scale, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Simple(
                Record(SetPageType, (ushort)unit, Floats(scale)),
                Rectangle(RedArgb, 0, 0, 0x04, 0x04)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(RedPixel);
        await Assert.That(Pixel(pixels, 0x06, 0x06)).IsEqualTo(0U);
    }

    /// <summary>Refuses a page scale that is not positive, not finite, in an unknown unit or of the wrong size.</summary>
    /// <param name="unit">The page unit.</param>
    /// <param name="scale">The page scale.</param>
    /// <param name="notSupported">Whether the refusal is a not-supported error.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PixelUnit, 0F, false)]
    [Arguments(PixelUnit, -1F, false)]
    [Arguments(PixelUnit, float.NaN, false)]
    [Arguments(0x07, 1F, true)]
    [Arguments(0x00, 1F, true)]
    public async Task Render_BadPageTransform_ThrowsTheMatchingException(int unit, float scale, bool notSupported, CancellationToken cancellationToken)
    {
        var file = Simple(Record(SetPageType, (ushort)unit, Floats(scale)));

        if (notSupported)
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Refuses transform records whose payload has the wrong size.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="length">The payload length in bytes.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetWorldType, 0x14)]
    [Arguments(ResetWorldType, 0x04)]
    [Arguments(MultiplyWorldType, 0x08)]
    [Arguments(TranslateWorldType, 0x04)]
    [Arguments(ScaleWorldType, 0x0C)]
    [Arguments(RotateWorldType, 0x08)]
    [Arguments(SetPageType, 0x08)]
    public async Task Render_TransformWithWrongPayloadSize_ThrowsInvalidData(ushort type, int length, CancellationToken cancellationToken)
    {
        var file = Simple(Record(type, 0, new byte[length]));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a transform operand that is infinite.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="count">The number of operands.</param>
    /// <param name="field">The operand to damage.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetWorldType, 0x06, 0)]
    [Arguments(SetWorldType, 0x06, 1)]
    [Arguments(SetWorldType, 0x06, 0x02)]
    [Arguments(SetWorldType, 0x06, 0x03)]
    [Arguments(SetWorldType, 0x06, 0x04)]
    [Arguments(SetWorldType, 0x06, 0x05)]
    [Arguments(MultiplyWorldType, 0x06, 0x05)]
    [Arguments(TranslateWorldType, 0x02, 0)]
    [Arguments(TranslateWorldType, 0x02, 1)]
    [Arguments(ScaleWorldType, 0x02, 0)]
    [Arguments(RotateWorldType, 1, 0)]
    public async Task Render_NonFiniteOperand_ThrowsInvalidData(ushort type, int count, int field, CancellationToken cancellationToken)
    {
        var values = new float[count];
        values[field] = float.PositiveInfinity;
        var file = Simple(Record(type, 0, Floats(values)));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a fill whose transformed corner overflows single precision, whichever corner it is.</summary>
    /// <param name="left">The rectangle left and top edge.</param>
    /// <param name="size">The rectangle width and height.</param>
    /// <param name="m11">The horizontal scale.</param>
    /// <param name="m21">The horizontal shear.</param>
    /// <param name="m22">The vertical scale.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, 1, Huge, 0F, 1F)]
    [Arguments(0, 0x02, Huge, 0F, 1F)]
    [Arguments(0, 0x02, 1F, 0F, Huge)]
    [Arguments(0, 1, Huge, Huge, 1F)]
    public async Task Render_OverflowingCorner_ThrowsInvalidData(int left, int size, float m11, float m21, float m22, CancellationToken cancellationToken)
    {
        var file = Simple(
            Record(SetWorldType, 0, Floats(m11, 0, m21, m22, 0, 0)),
            Rectangle(RedArgb, left, left, size, size));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Creates the operand of a world operation: a translation, a scale or a scale matrix.</summary>
    /// <param name="type">The operation record type.</param>
    /// <returns>The operand bytes.</returns>
    private static byte[] Operand(ushort type) => type switch
    {
        TranslateWorldType => Floats(0x02, 0),
        ScaleWorldType => Floats(0x02, 0x02),
        _ => Floats(0x02, 0, 0, 0x02, 0, 0),
    };
}
