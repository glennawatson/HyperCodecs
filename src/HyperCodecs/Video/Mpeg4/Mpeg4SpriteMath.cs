// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Turns the warping point displacements of a sprite picture into the affine warp of ISO/IEC 14496-2 section 7.8.4.</summary>
internal static class Mpeg4SpriteMath
{
    /// <summary>The factor of two in the warp formulas.</summary>
    private const long Two = 2;

    /// <summary>The number of sixteenth sample steps in a sample.</summary>
    private const long Sixteen = 16;

    /// <summary>The number of warping points of a rotation and zoom.</summary>
    private const int TwoPoints = 2;

    /// <summary>The fractional bits the general warp carries.</summary>
    private const int GeneralShift = 16;

    /// <summary>The extra fractional bits of the chroma offsets compared with the luma offsets.</summary>
    private const int ChromaExtraShift = 2;

    /// <summary>The most 16 bit precision the offsets and deltas may reach before they overflow.</summary>
    private const long Limit = int.MaxValue;

    /// <summary>Computes the warp of a sprite picture.</summary>
    /// <param name="scale">The constants of the picture size and accuracy.</param>
    /// <param name="pointCount">The number of warping points the layer codes.</param>
    /// <param name="warp">The displacements of the picture.</param>
    /// <returns>The warp.</returns>
    /// <exception cref="InvalidDataException">The warp overflows the integer range the interpolation uses.</exception>
    internal static Mpeg4SpriteParameters Compute(in Mpeg4SpriteScale scale, int pointCount, in Mpeg4WarpPoints warp)
    {
        var references = CreateReferences(scale, warp);
        var raw = pointCount switch
        {
            0 => new RawWarp(0, 0, 0, 0, scale.TwiceStepsPerSample, 0, 0, scale.TwiceStepsPerSample, 0, 0),
            1 => CreateTranslation(scale, references),
            TwoPoints => CreateTwoPointWarp(scale, references, CreateVirtualReferences(scale, references)),
            _ => CreateThreePointWarp(scale, references, CreateVirtualReferences(scale, references)),
        };
        return Simplify(scale, pointCount, raw);
    }

    /// <summary>Divides and rounds half away from zero.</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The positive denominator.</param>
    /// <returns>The rounded quotient.</returns>
    private static long RoundedDivide(long numerator, long denominator) =>
        (numerator >= 0 ? numerator + (denominator >> 1) : numerator - (denominator >> 1)) / denominator;

    /// <summary>Converts the displacements to the sprite reference points.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="warp">The displacements.</param>
    /// <returns>The reference points.</returns>
    private static References CreateReferences(in Mpeg4SpriteScale scale, in Mpeg4WarpPoints warp)
    {
        var half = scale.TwiceStepsPerSample >> 1;
        return new(
            half * warp.FirstX,
            half * warp.FirstY,
            half * ((Two * scale.Width) + warp.FirstX + warp.SecondX),
            half * (warp.FirstY + warp.SecondY),
            half * (warp.FirstX + warp.ThirdX),
            half * ((Two * scale.Height) + warp.FirstY + warp.ThirdY));
    }

    /// <summary>Converts the sprite reference points to the points of the power of two sized picture.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="reference">The reference points.</param>
    /// <returns>The virtual reference points.</returns>
    private static VirtualReferences CreateVirtualReferences(in Mpeg4SpriteScale scale, in References reference)
    {
        long width = scale.Width;
        long height = scale.Height;
        long powerWidth = scale.PowerWidth;
        long powerHeight = scale.PowerHeight;
        long stepRatio = scale.SixteenthStepRatio;
        return new(
            (Sixteen * powerWidth) + RoundedDivide(((width - powerWidth) * stepRatio * reference.FirstX) + (powerWidth * ((stepRatio * reference.SecondX) - (Sixteen * width))), width),
            RoundedDivide(((width - powerWidth) * stepRatio * reference.FirstY) + (powerWidth * stepRatio * reference.SecondY), width),
            RoundedDivide(((height - powerHeight) * stepRatio * reference.FirstX) + (powerHeight * stepRatio * reference.ThirdX), height),
            (Sixteen * powerHeight) + RoundedDivide(((height - powerHeight) * stepRatio * reference.FirstY) + (powerHeight * ((stepRatio * reference.ThirdY) - (Sixteen * height))), height));
    }

    /// <summary>Creates the warp of one warping point, which is a translation.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="reference">The reference points.</param>
    /// <returns>The warp.</returns>
    private static RawWarp CreateTranslation(in Mpeg4SpriteScale scale, in References reference) =>
        new(
            reference.FirstX,
            reference.FirstY,
            (reference.FirstX >> 1) | (reference.FirstX & 1),
            (reference.FirstY >> 1) | (reference.FirstY & 1),
            scale.TwiceStepsPerSample,
            0,
            0,
            scale.TwiceStepsPerSample,
            0,
            0);

    /// <summary>Creates the warp of two warping points, which is a rotation and zoom.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="reference">The reference points.</param>
    /// <param name="virtualReference">The virtual reference points.</param>
    /// <returns>The warp.</returns>
    private static RawWarp CreateTwoPointWarp(in Mpeg4SpriteScale scale, in References reference, in VirtualReferences virtualReference)
    {
        var shift = scale.WidthLogarithm + scale.ExtraFractionBits;
        long stepRatio = scale.SixteenthStepRatio;
        var cosine = (-stepRatio * reference.FirstX) + virtualReference.HorizontalX;
        var sine = (stepRatio * reference.FirstY) - virtualReference.HorizontalY;
        var sineVertical = (-stepRatio * reference.FirstY) + virtualReference.HorizontalY;
        var rounding = 1L << (shift - 1);
        return new(
            (reference.FirstX << shift) + rounding,
            (reference.FirstY << shift) + rounding,
            cosine + sine + (Two * scale.PowerWidth * stepRatio * reference.FirstX) - (Sixteen * scale.PowerWidth) + (1L << (shift + 1)),
            sineVertical + cosine + (Two * scale.PowerWidth * stepRatio * reference.FirstY) - (Sixteen * scale.PowerWidth) + (1L << (shift + 1)),
            cosine,
            sine,
            sineVertical,
            cosine,
            shift,
            shift + ChromaExtraShift);
    }

    /// <summary>Creates the warp of three warping points, which is a general affine warp.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="reference">The reference points.</param>
    /// <param name="virtualReference">The virtual reference points.</param>
    /// <returns>The warp.</returns>
    private static RawWarp CreateThreePointWarp(in Mpeg4SpriteScale scale, in References reference, in VirtualReferences virtualReference)
    {
        var smaller = Math.Min(scale.WidthLogarithm, scale.HeightLogarithm);
        long powerWidthShifted = scale.PowerWidth >> smaller;
        long powerHeightShifted = scale.PowerHeight >> smaller;
        var shift = scale.WidthLogarithm + scale.HeightLogarithm + scale.ExtraFractionBits - smaller;
        long stepRatio = scale.SixteenthStepRatio;
        var rounding = 1L << (shift - 1);
        var chromaRounding = 1L << (shift + 1);
        var horizontalAcross = (-stepRatio * reference.FirstX) + virtualReference.HorizontalX;
        var horizontalDown = (-stepRatio * reference.FirstX) + virtualReference.VerticalX;
        var verticalAcross = (-stepRatio * reference.FirstY) + virtualReference.HorizontalY;
        var verticalDown = (-stepRatio * reference.FirstY) + virtualReference.VerticalY;
        var chromaBase = Two * scale.PowerWidth * powerHeightShifted;
        var sixteenAreas = Sixteen * scale.PowerWidth * powerHeightShifted;
        return new(
            (reference.FirstX << shift) + rounding,
            (reference.FirstY << shift) + rounding,
            (horizontalAcross * powerHeightShifted) + (horizontalDown * powerWidthShifted) + (chromaBase * stepRatio * reference.FirstX) - sixteenAreas + chromaRounding,
            (verticalAcross * powerHeightShifted) + (verticalDown * powerWidthShifted) + (chromaBase * stepRatio * reference.FirstY) - sixteenAreas + chromaRounding,
            horizontalAcross * powerHeightShifted,
            horizontalDown * powerWidthShifted,
            verticalAcross * powerHeightShifted,
            verticalDown * powerWidthShifted,
            shift,
            shift + ChromaExtraShift);
    }

    /// <summary>Replaces a warp that only translates with a plain translation and checks the integer range of the rest.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="pointCount">The number of warping points the layer codes.</param>
    /// <param name="raw">The warp before simplification.</param>
    /// <returns>The warp the interpolation uses.</returns>
    /// <exception cref="InvalidDataException">The warp overflows the integer range the interpolation uses.</exception>
    private static Mpeg4SpriteParameters Simplify(in Mpeg4SpriteScale scale, int pointCount, in RawWarp raw)
    {
        var accuracy = scale.Accuracy;
        var unitStep = (long)scale.TwiceStepsPerSample << raw.LumaShift;
        var translates = raw.ColumnDeltaX == unitStep && raw.RowDeltaX == 0 && raw.ColumnDeltaY == 0 && raw.RowDeltaY == unitStep;
        if (translates)
        {
            return new(
                1,
                accuracy,
                0,
                0,
                (int)(raw.LumaOffsetX >> raw.LumaShift),
                (int)(raw.LumaOffsetY >> raw.LumaShift),
                (int)(raw.ChromaOffsetX >> raw.ChromaShift),
                (int)(raw.ChromaOffsetY >> raw.ChromaShift),
                scale.TwiceStepsPerSample,
                0,
                0,
                scale.TwiceStepsPerSample);
        }

        var lumaScale = GeneralShift - raw.LumaShift;
        var chromaScale = GeneralShift - raw.ChromaShift;
        var widened = new RawWarp(
            raw.LumaOffsetX << lumaScale,
            raw.LumaOffsetY << lumaScale,
            raw.ChromaOffsetX << chromaScale,
            raw.ChromaOffsetY << chromaScale,
            raw.ColumnDeltaX << lumaScale,
            raw.RowDeltaX << lumaScale,
            raw.ColumnDeltaY << lumaScale,
            raw.RowDeltaY << lumaScale,
            GeneralShift,
            GeneralShift);
        return chromaScale < 0 || !FitsRange(scale, raw, widened)
            ? throw new InvalidDataException("An MPEG-4 sprite warp overflows the interpolation range.")
            : new(
                pointCount,
                accuracy,
                GeneralShift,
                GeneralShift,
                (int)widened.LumaOffsetX,
                (int)widened.LumaOffsetY,
                (int)widened.ChromaOffsetX,
                (int)widened.ChromaOffsetY,
                (int)widened.ColumnDeltaX,
                (int)widened.RowDeltaX,
                (int)widened.ColumnDeltaY,
                (int)widened.RowDeltaY);
    }

    /// <summary>Tests that the widened warp stays inside the integer range over the whole picture.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="raw">The warp before widening.</param>
    /// <param name="widened">The warp with 16 fractional bits.</param>
    /// <returns><see langword="true"/> when no intermediate value overflows.</returns>
    private static bool FitsRange(in Mpeg4SpriteScale scale, in RawWarp raw, in RawWarp widened)
    {
        var lumaLimit = Limit >> (GeneralShift - raw.LumaShift);
        var chromaShift = raw.ChromaShift - raw.LumaShift;
        return AllBelow(
                lumaLimit,
                [
                    raw.LumaOffsetX,
                    raw.LumaOffsetY,
                    raw.ColumnDeltaX,
                    raw.RowDeltaX,
                    raw.ColumnDeltaY,
                    raw.RowDeltaY,
                    raw.ChromaOffsetX >> chromaShift,
                    raw.ChromaOffsetY >> chromaShift,
                ])
            && AxisFits(scale, widened.LumaOffsetX, widened.ColumnDeltaX, widened.RowDeltaX)
            && AxisFits(scale, widened.LumaOffsetY, widened.ColumnDeltaY, widened.RowDeltaY);
    }

    /// <summary>Tests that every value has a magnitude below a limit.</summary>
    /// <param name="limit">The limit.</param>
    /// <param name="values">The values.</param>
    /// <returns><see langword="true"/> when no value reaches the limit.</returns>
    private static bool AllBelow(long limit, ReadOnlySpan<long> values)
    {
        foreach (var value in values)
        {
            if (Math.Abs(value) >= limit)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tests one axis of the widened warp over the whole picture.</summary>
    /// <param name="scale">The scale constants.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="columnDelta">The step to the next sample in a row.</param>
    /// <param name="rowDelta">The step to the next row.</param>
    /// <returns><see langword="true"/> when every corner stays inside the integer range.</returns>
    private static bool AxisFits(in Mpeg4SpriteScale scale, long offset, long columnDelta, long rowDelta)
    {
        const int Margin = 16;
        long across = scale.Width + Margin;
        long down = scale.Height + Margin;
        var columnStep = columnDelta - ((long)scale.TwiceStepsPerSample << GeneralShift);
        var rowStep = rowDelta - ((long)scale.TwiceStepsPerSample << GeneralShift);
        return AllBelow(
            Limit,
            [
                offset + (columnDelta * across),
                offset + (rowDelta * down),
                offset + (columnDelta * across) + (rowDelta * down),
                columnDelta * across,
                rowDelta * down,
                columnStep,
                rowStep,
                offset + (columnStep * across),
                offset + (rowStep * down),
                offset + (columnStep * across) + (rowStep * down),
            ]);
    }

    /// <summary>The warp in 64 bit arithmetic.</summary>
    /// <param name="LumaOffsetX">The luma horizontal offset.</param>
    /// <param name="LumaOffsetY">The luma vertical offset.</param>
    /// <param name="ChromaOffsetX">The chroma horizontal offset.</param>
    /// <param name="ChromaOffsetY">The chroma vertical offset.</param>
    /// <param name="ColumnDeltaX">The horizontal step to the next sample in a row.</param>
    /// <param name="RowDeltaX">The horizontal step to the next row.</param>
    /// <param name="ColumnDeltaY">The vertical step to the next sample in a row.</param>
    /// <param name="RowDeltaY">The vertical step to the next row.</param>
    /// <param name="LumaShift">The fractional bits of the luma values.</param>
    /// <param name="ChromaShift">The fractional bits of the chroma offsets.</param>
    private readonly record struct RawWarp(
        long LumaOffsetX,
        long LumaOffsetY,
        long ChromaOffsetX,
        long ChromaOffsetY,
        long ColumnDeltaX,
        long RowDeltaX,
        long ColumnDeltaY,
        long RowDeltaY,
        int LumaShift,
        int ChromaShift);

    /// <summary>The sprite reference points.</summary>
    /// <param name="FirstX">The horizontal position of the first point.</param>
    /// <param name="FirstY">The vertical position of the first point.</param>
    /// <param name="SecondX">The horizontal position of the second point.</param>
    /// <param name="SecondY">The vertical position of the second point.</param>
    /// <param name="ThirdX">The horizontal position of the third point.</param>
    /// <param name="ThirdY">The vertical position of the third point.</param>
    private readonly record struct References(long FirstX, long FirstY, long SecondX, long SecondY, long ThirdX, long ThirdY);

    /// <summary>The reference points moved onto a power of two sized picture.</summary>
    /// <param name="HorizontalX">The horizontal position of the top right virtual point.</param>
    /// <param name="HorizontalY">The vertical position of the top right virtual point.</param>
    /// <param name="VerticalX">The horizontal position of the bottom left virtual point.</param>
    /// <param name="VerticalY">The vertical position of the bottom left virtual point.</param>
    private readonly record struct VirtualReferences(long HorizontalX, long HorizontalY, long VerticalX, long VerticalY);
}
