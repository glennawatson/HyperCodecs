// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The motion vector a macroblock of a sprite picture is given when it uses global motion: the average of the warp over the macroblock (ISO/IEC 14496-2 section 7.8.6).</summary>
internal static class Mpeg4SpriteVectors
{
    /// <summary>The number of luminance samples across a macroblock.</summary>
    private const int Side = Mpeg4Constants.MacroblockSide;

    /// <summary>The bits that turn the vector range code into the largest vector component's size.</summary>
    private const int RangeBits = 4;

    /// <summary>The extra bits the sum of the warp over a macroblock has: the 256 samples.</summary>
    private const int SampleBits = 8;

    /// <summary>Computes the vector of a macroblock.</summary>
    /// <param name="sprite">The warp.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="rangeCode">The forward motion vector range code.</param>
    /// <param name="quarterPixel">Whether vectors have quarter sample precision.</param>
    /// <returns>The vector in half or quarter samples.</returns>
    internal static Mpeg4Vector Compute(in Mpeg4SpriteParameters sprite, int column, int row, int rangeCode, bool quarterPixel)
    {
        var limit = 1 << (rangeCode + RangeBits);
        var quarter = quarterPixel ? 1 : 0;
        return new(
            Math.Clamp(Component(sprite, column, row, quarter, false), -limit, limit - 1),
            Math.Clamp(Component(sprite, column, row, quarter, true), -limit, limit - 1));
    }

    /// <summary>Computes one component of the vector.</summary>
    /// <param name="sprite">The warp.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="quarter">1 for quarter sample vectors, otherwise 0.</param>
    /// <param name="vertical">Whether to compute the vertical component.</param>
    /// <returns>The component before it is limited.</returns>
    private static int Component(in Mpeg4SpriteParameters sprite, int column, int row, int quarter, bool vertical)
    {
        var offset = vertical ? sprite.LumaOffsetY : sprite.LumaOffsetX;
        if (sprite.WarpPoints == 1)
        {
            return RoundShift(offset * (1 << quarter), sprite.Accuracy);
        }

        var deltaX = vertical ? sprite.ColumnDeltaY : sprite.ColumnDeltaX;
        var deltaY = vertical ? sprite.RowDeltaY : sprite.RowDeltaX;
        var unit = 1 << (sprite.LumaShift + sprite.Accuracy + 1);
        if (vertical)
        {
            deltaY -= unit;
        }
        else
        {
            deltaX -= unit;
        }

        var start = unchecked(offset + (deltaX * column * Side) + (deltaY * row * Side));
        var sum = 0;
        for (var y = 0; y < Side; y++)
        {
            var value = unchecked(start + (deltaY * y));
            for (var x = 0; x < Side; x++)
            {
                sum += value >> sprite.LumaShift;
                value = unchecked(value + deltaX);
            }
        }

        return RoundShift(sum, sprite.Accuracy + SampleBits - quarter);
    }

    /// <summary>Shifts right, rounding half away from zero.</summary>
    /// <param name="value">The value.</param>
    /// <param name="shift">The number of bits.</param>
    /// <returns>The rounded result.</returns>
    private static int RoundShift(int value, int shift)
    {
        var half = (1 << shift) >> 1;
        return value > 0 ? (value + half) >> shift : (value + half - 1) >> shift;
    }
}
