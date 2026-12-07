// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.H263;

/// <summary>The rounding, displacements and virtual grid used to transform each picture plane.</summary>
/// <param name="Grid">The virtual luma grid.</param>
/// <param name="Horizontal">The horizontal displacements at the virtual corners.</param>
/// <param name="Vertical">The vertical displacements at the virtual corners.</param>
/// <param name="FractionBits">The precision of the sample coordinates, in fractional bits.</param>
/// <param name="RowShift">The binary shift that converts a scanline accumulator to sample coordinates.</param>
/// <param name="RoundingType">The current picture's RTYPE bit, used as RCRPR by Annex P.</param>
internal readonly record struct H263WarpInterpolator(
    H263WarpGrid Grid,
    H263WarpAxis Horizontal,
    H263WarpAxis Vertical,
    int FractionBits,
    int RowShift,
    bool RoundingType)
{
    /// <summary>Gets the offset added to the weighted sample sum before division.</summary>
    internal int Rounding => (1 << ((FractionBits << 1) - 1)) - (RoundingType ? 0 : 1);

    /// <summary>Finds the affine steps for the horizontal and vertical coordinates along one row.</summary>
    /// <param name="row">The output row within the current plane.</param>
    /// <param name="subsampled">Whether the plane has half the luma dimensions.</param>
    /// <returns>The initial coordinates and their steps.</returns>
    internal H263WarpScanline Scanline(int row, bool subsampled)
    {
        const int LumaScale = 2;
        var scale = subsampled ? 1 : LumaScale;
        var height = Grid.VirtualHeight * scale;
        var width = Grid.VirtualWidth * scale;
        var center = (row << 1) + 1;
        var horizontalLeft = Blend(Horizontal.TopLeft, Horizontal.BottomLeft, center, height);
        var horizontalRight = Blend(Horizontal.TopRight, Horizontal.BottomRight, center, height);
        var verticalLeft = Blend(Vertical.TopLeft, Vertical.BottomLeft, center, height);
        var verticalRight = Blend(Vertical.TopRight, Vertical.BottomRight, center, height);
        var horizontalChange = horizontalRight - horizontalLeft;
        var verticalChange = verticalRight - verticalLeft;
        var referenceStep = 1L << (RowShift + FractionBits);
        var rounding = 1L << (RowShift - 1);
        return new(
            ((long)horizontalLeft * width) + horizontalChange + rounding,
            (row * referenceStep) + ((long)verticalLeft * width) + verticalChange + rounding,
            referenceStep + (horizontalChange << 1),
            verticalChange << 1);
    }

    /// <summary>Interpolates a virtual displacement at the center of one row.</summary>
    /// <param name="top">The value at the top of the virtual grid.</param>
    /// <param name="bottom">The value at the bottom of the virtual grid.</param>
    /// <param name="center">The row center in doubled plane coordinates.</param>
    /// <param name="height">The virtual height in doubled plane coordinates.</param>
    /// <returns>The interpolated displacement.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Blend(int top, int bottom, int center, int height) =>
        H263WarpAxis.DivideRounded(((long)(height - center) * top) + ((long)center * bottom), height);
}
