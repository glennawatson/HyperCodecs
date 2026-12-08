// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks device context records: mapping modes, world transforms, clips and fill modes.</summary>
public sealed class EmfContextTests
{
    /// <summary>The anisotropic map mode.</summary>
    private const uint Anisotropic = 0x08;

    /// <summary>The isotropic map mode.</summary>
    private const uint Isotropic = 0x07;

    /// <summary>The text map mode.</summary>
    private const uint Text = 0x01;

    /// <summary>The modify-transform mode that resets to identity.</summary>
    private const uint Identity = 0x01;

    /// <summary>The modify-transform mode that multiplies on the left.</summary>
    private const uint MultiplyLeft = 0x02;

    /// <summary>The modify-transform mode that multiplies on the right.</summary>
    private const uint MultiplyRight = 0x03;

    /// <summary>The modify-transform mode that replaces the transform.</summary>
    private const uint Replace = 0x04;

    /// <summary>The largest finite single-precision value, rounded down for easy writing.</summary>
    private const float Huge = 3e38F;

    /// <summary>Scales a rectangle with independent horizontal and vertical window and viewport extents.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AnisotropicExtents_ScalesEachAxis(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Record(SetMapModeType, Anisotropic),
                Signed(SetWindowExtentType, 1, 1),
                Signed(SetViewportExtentType, 0x02, 0x03),
                Rectangle(1, 1, 0x03, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x03)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x06, 0x05)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 0x02, 0x06)).IsEqualTo(0U);
    }

    /// <summary>Uses the smaller scale on both axes in the isotropic mode.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_IsotropicExtents_UsesTheSmallerScale(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Record(SetMapModeType, Isotropic),
                Signed(SetWindowExtentType, 1, 1),
                Signed(SetViewportExtentType, 0x02, 0x03),
                Rectangle(1, 1, 0x03, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x05, 0x03)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x05, 0x04)).IsEqualTo(0U);
    }

    /// <summary>Flips the picture when the isotropic viewport extent is negative.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_IsotropicNegativeExtent_KeepsTheSignOfEachAxis(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Record(SetMapModeType, Isotropic),
                Signed(SetViewportOriginType, 0x08, 0),
                Signed(SetViewportExtentType, -1, 1),
                Rectangle(1, 1, 0x03, 0x03)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x06, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x07, 1)).IsEqualTo(0U);
    }

    /// <summary>Keeps the previous scale when an extent has a zero axis or the map mode is the default.</summary>
    /// <param name="mode">The map mode to select first, or zero to keep the default.</param>
    /// <param name="windowFirst">Whether the zero extent is sent to the window instead of the viewport.</param>
    /// <param name="x">The horizontal extent.</param>
    /// <param name="y">The vertical extent.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Anisotropic, false, 0, 5)]
    [Arguments(Anisotropic, false, 5, 0)]
    [Arguments(Anisotropic, true, 0, 5)]
    [Arguments(Anisotropic, true, 5, 0)]
    [Arguments(0U, false, 5, 5)]
    [Arguments(0U, true, 5, 5)]
    public async Task Decode_UnusableExtent_KeepsTheUnitScale(uint mode, bool windowFirst, int x, int y, CancellationToken cancellationToken)
    {
        var extent = windowFirst ? SetWindowExtentType : SetViewportExtentType;
        List<byte[]> records = [Brush(1, RedReference), Select(Stock | 0x08), Select(1)];
        if (mode != 0)
        {
            records.Add(Record(SetMapModeType, mode));
        }

        records.Add(Signed(extent, x, y));
        records.Add(Rectangle(1, 1, 0x03, 0x02));

        var pixels = Render(Create([.. records]), cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x02, 1)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x03, 1)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 1, 0x02)).IsEqualTo(0U);
    }

    /// <summary>Moves the picture by the window and viewport origins.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Origins_ShiftsTheDrawing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Signed(SetWindowOriginType, 1, 0),
                Signed(SetViewportOriginType, 0, 1),
                Rectangle(0x02, 1, 0x04, 0x03)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 1, 0x02)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x02, 0x03)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x03, 0x02)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 1, 0x04)).IsEqualTo(0U);
    }

    /// <summary>Accepts the supported map modes and refuses the others.</summary>
    /// <param name="mode">The map mode.</param>
    /// <param name="supported">Whether the mode is supported.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Text, true)]
    [Arguments(Isotropic, true)]
    [Arguments(Anisotropic, true)]
    [Arguments(0x02U, false)]
    [Arguments(0x00U, false)]
    public async Task Decode_MapMode_AcceptsOnlySupportedModes(uint mode, bool supported, CancellationToken cancellationToken)
    {
        var file = Create(Record(SetMapModeType, mode));

        if (supported)
        {
            await Assert.That(Render(file, cancellationToken).Length).IsEqualTo(Width * Height);
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Replaces the world transform and then composes onto it in each mode.</summary>
    /// <param name="mode">The modify-transform mode.</param>
    /// <param name="left">The expected first column of the red square.</param>
    /// <param name="top">The expected first row of the red square.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MultiplyLeft, 3, 2)]
    [Arguments(MultiplyRight, 4, 2)]
    [Arguments(Replace, 2, 2)]
    [Arguments(Identity, 1, 1)]
    public async Task Decode_ModifyWorldTransform_ComposesInTheRequestedOrder(uint mode, int left, int top, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Transform(SetWorldTransformType, null, 1, 0, 0, 1, 1, 0),
                Transform(ModifyWorldTransformType, mode, 0x02, 0, 0, 0x02, 0, 0),
                Rectangle(1, 1, 0x02, 0x02)),
            cancellationToken);

        await Assert.That(Pixel(pixels, left, top)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, left - 1, top)).IsEqualTo(0U);
    }

    /// <summary>Refuses a composition mode that does not exist.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ModifyWorldTransformWithUnknownMode_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Create(Transform(ModifyWorldTransformType, 0x09, 1, 0, 0, 1, 0, 0));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a composition whose result overflows single precision.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ModifyWorldTransformOverflow_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Create(
            Transform(SetWorldTransformType, null, Huge, 0, 0, Huge, 0, 0),
            Transform(ModifyWorldTransformType, MultiplyRight, Huge, 0, 0, Huge, 0, 0));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a transform that carries a nonfinite field.</summary>
    /// <param name="field">The index of the field to damage.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task Decode_NonFiniteTransformField_ThrowsInvalidData(int field, CancellationToken cancellationToken)
    {
        var values = new float[] { 1, 0, 0, 1, 0, 0 };
        values[field] = float.PositiveInfinity;
        var file = Create(Transform(SetWorldTransformType, null, values));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Overflows only the stated component of a composed matrix.</summary>
    /// <param name="existing">The index of the huge component of the current transform.</param>
    /// <param name="added">The index of the huge component of the added transform.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(0, 1)]
    [Arguments(2, 0)]
    [Arguments(2, 1)]
    [Arguments(4, 0)]
    [Arguments(4, 1)]
    public async Task Decode_ComposedMatrixOverflowsOneComponent_ThrowsInvalidData(int existing, int added, CancellationToken cancellationToken)
    {
        float[] current = [0, 0, 0, 0, 0, 0];
        current[existing] = Huge;
        float[] extra = [0, 0, 0, 0, 0, 0];
        extra[added] = Huge;
        var file = Create(
            Transform(SetWorldTransformType, null, current),
            Transform(ModifyWorldTransformType, MultiplyRight, extra));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Applies both polygon fill rules to a contour with a nested same-direction hole.</summary>
    /// <param name="mode">The fill mode record value.</param>
    /// <param name="filled">Whether the middle of the contour is filled.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x01U, false)]
    [Arguments(0x02U, true)]
    public async Task Decode_PolygonFillMode_SelectsTheFillRule(uint mode, bool filled, CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Record(SetPolygonFillModeType, mode),
                Points(PolygonType, 0, 0, 0x0A, 0, 0x0A, 0x0A, 0, 0x0A, 0, 0, 0x03, 0x03, 0x07, 0x03, 0x07, 0x07, 0x03, 0x07, 0x03, 0x03)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(filled ? Red : 0U);
        await Assert.That(Pixel(pixels, 1, 0x05)).IsEqualTo(Red);
    }

    /// <summary>Refuses a fill mode other than alternate or winding.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownPolygonFillMode_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Create(Record(SetPolygonFillModeType, 0x03));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Clips later drawing to the intersected rectangle.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_IntersectClip_LimitsLaterDrawing(CancellationToken cancellationToken)
    {
        var pixels = Render(
            Create(
                Brush(1, RedReference),
                Select(Stock | 0x08),
                Select(1),
                Signed(IntersectClipType, 0x02, 0x02, 0x06, 0x06),
                Rectangle(0, 0, 0x0A, 0x0A)),
            cancellationToken);

        await Assert.That(Pixel(pixels, 0x02, 0x02)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x05, 0x05)).IsEqualTo(Red);
        await Assert.That(Pixel(pixels, 0x06, 0x05)).IsEqualTo(0U);
        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(0U);
    }

    /// <summary>Refuses a clip when the world transform rotates or shears the rectangle.</summary>
    /// <param name="shearY">The vertical shear component.</param>
    /// <param name="shearX">The horizontal shear component.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1F, 0F)]
    [Arguments(0F, 1F)]
    public async Task Decode_ClipUnderRotation_ThrowsNotSupported(float shearY, float shearX, CancellationToken cancellationToken)
    {
        var file = Create(
            Transform(SetWorldTransformType, null, 1, shearY, shearX, 1, 0, 0),
            Signed(IntersectClipType, 0, 0, 0x04, 0x04));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts records that carry no drawing state, provided they are complete.</summary>
    /// <param name="type">The record type.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x39U)]
    [Arguments(0x19U)]
    [Arguments(0x12U)]
    [Arguments(0x62U)]
    [Arguments(0x10U)]
    [Arguments(0x3AU)]
    [Arguments(0x15U)]
    [Arguments(0x16U)]
    [Arguments(0x18U)]
    public async Task Decode_NeutralRecord_IsAcceptedWhenComplete(uint type, CancellationToken cancellationToken)
    {
        var complete = Create(Record(type, 1));
        var truncated = Create(Record(type));

        await Assert.That(Render(complete, cancellationToken).Length).IsEqualTo(Width * Height);
        await Assert.That(() => Render(truncated, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the brush origin record against its eight-byte payload.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BrushOrigin_RequiresBothCoordinates(CancellationToken cancellationToken)
    {
        await Assert.That(Render(Create(Record(SetBrushOriginType, 1, 1)), cancellationToken).Length).IsEqualTo(Width * Height);
        await Assert.That(() => Render(Create(Record(SetBrushOriginType, 1)), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts only the copy-pen raster operation.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RasterMode_AcceptsOnlyCopyPen(CancellationToken cancellationToken)
    {
        await Assert.That(Render(Create(Record(SetRasterModeType, 0x0D)), cancellationToken).Length).IsEqualTo(Width * Height);
        await Assert.That(() => Render(Create(Record(SetRasterModeType, 0x07)), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts a comment that fits its record and refuses one that does not.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Comment_MustFitItsRecord(CancellationToken cancellationToken)
    {
        await Assert.That(Render(Create(Record(CommentType, 0x04, 0x01020304)), cancellationToken).Length).IsEqualTo(Width * Height);
        await Assert.That(() => Render(Create(Record(CommentType, 0x05, 0x01020304)), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a record type the decoder does not replay.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownRecord_ThrowsNotSupported(CancellationToken cancellationToken) =>
        await Assert.That(() => Render(Create(Record(0x7F)), cancellationToken)).Throws<NotSupportedException>();
}
