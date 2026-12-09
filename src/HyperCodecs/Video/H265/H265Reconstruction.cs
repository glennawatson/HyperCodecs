// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.H265;

/// <summary>Turns the coefficient levels of a block into residual samples and adds them to the prediction already in the picture (8.6.2, 8.6.5 and 8.6.7).</summary>
internal static class H265Reconstruction
{
    /// <summary>The side of the block that uses the DST for intra luma.</summary>
    private const int DiscreteSineTransformLog2 = 2;

    /// <summary>The side of the blocks whose skipped transform may be rotated.</summary>
    private const int RotatedSide = 4;

    /// <summary>The bits that bit depth and the final shift add up to.</summary>
    private const int ShiftTotal = 20;

    /// <summary>The shift of a skipped transform block, before the size term.</summary>
    private const int SkipShiftBase = 5;

    /// <summary>The 16 bit samples in a 128 bit vector.</summary>
    private const int Lanes = 8;

    /// <summary>The 32 bit values in a 128 bit vector.</summary>
    private const int HalfLanes = 4;

    /// <summary>Adds the residual of a block to the picture and clears the coefficient array.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">Describes the block.</param>
    /// <param name="result">What reading the residual found.</param>
    /// <param name="x">The column of the block's first sample in its colour plane.</param>
    /// <param name="y">The row of the block's first sample in its colour plane.</param>
    internal static void Add(H265SliceContext context, in H265ResidualBlock block, H265ResidualResult result, int x, int y)
    {
        var side = 1 << block.Log2Size;
        var levels = context.Coefficients.AsSpan(0, side * side);
        var bitDepth = block.ComponentIndex == 0 ? context.SequenceParameterSet.BitDepthLuma : context.SequenceParameterSet.BitDepthChroma;
        var rotate = context.SequenceParameterSet.Range.TransformSkipRotation && side == RotatedSide && block.Intra;
        var residual = levels;
        var transformed = false;
        if (block.Bypass)
        {
            if (rotate)
            {
                levels.Reverse();
            }
        }
        else
        {
            H265Dequantizer.Scale(context, levels, block, result.TransformSkip, result.Extent);
            if (result.TransformSkip)
            {
                SkipTransform(levels, block, rotate, bitDepth);
            }
            else
            {
                // The inverse transform writes the residual to its own buffer, so only the part of the coefficient array that held coefficients needs clearing.
                residual = context.ResidualSamples.AsSpan(0, levels.Length);
                var discreteSineTransform = block.Intra && block.Log2Size == DiscreteSineTransformLog2 && block.ComponentIndex == 0;
                H265Transform.Inverse(levels, residual, block.Log2Size, discreteSineTransform, bitDepth, result.Extent, context.Scratch);
                transformed = true;
            }
        }

        Accumulate(residual, side, result.ResidualDifferentialPulseCodeModulation);
        AddToPicture(context, residual, block.ComponentIndex, new(x, y, side, side), bitDepth);
        if (transformed)
        {
            ClearExtent(levels, side, result.Extent);
        }
        else
        {
            levels.Clear();
        }
    }

    /// <summary>Clears the part of a coefficient array that can hold coefficients.</summary>
    /// <param name="levels">The coefficients, row after row.</param>
    /// <param name="side">The block side.</param>
    /// <param name="extent">The columns and rows that can hold coefficients.</param>
    private static void ClearExtent(Span<int> levels, int side, H265BlockExtent extent)
    {
        for (var row = 0; row <= extent.LastRow; row++)
        {
            levels.Slice(row * side, extent.LastColumn + 1).Clear();
        }
    }

    /// <summary>Applies the shift that replaces the transform for a block that skips it.</summary>
    /// <param name="levels">The scaled coefficients, replaced by residual samples.</param>
    /// <param name="block">Describes the block.</param>
    /// <param name="rotate">Whether the block is rotated by half a turn.</param>
    /// <param name="bitDepth">The bit depth of the colour component.</param>
    private static void SkipTransform(Span<int> levels, in H265ResidualBlock block, bool rotate, int bitDepth)
    {
        if (rotate)
        {
            levels.Reverse();
        }

        var shift = ShiftTotal - bitDepth;
        var up = SkipShiftBase + block.Log2Size;
        var round = 1 << (shift - 1);
        for (var index = 0; index < levels.Length; index++)
        {
            levels[index] = ((levels[index] << up) + round) >> shift;
        }
    }

    /// <summary>Accumulates residual samples along rows or columns for residual DPCM (8.6.5).</summary>
    /// <param name="residual">The residual samples.</param>
    /// <param name="side">The block side.</param>
    /// <param name="mode">The direction.</param>
    private static void Accumulate(Span<int> residual, int side, H265ResidualDifferentialPulseCodeModulationMode mode)
    {
        if (mode == H265ResidualDifferentialPulseCodeModulationMode.Horizontal)
        {
            for (var y = 0; y < side; y++)
            {
                for (var x = 1; x < side; x++)
                {
                    residual[(y * side) + x] += residual[(y * side) + x - 1];
                }
            }
        }
        else if (mode == H265ResidualDifferentialPulseCodeModulationMode.Vertical)
        {
            for (var y = 1; y < side; y++)
            {
                for (var x = 0; x < side; x++)
                {
                    residual[(y * side) + x] += residual[((y - 1) * side) + x];
                }
            }
        }
    }

    /// <summary>Adds residual samples to the prediction in the picture and clips the sums to the sample range.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="residual">The residual samples.</param>
    /// <param name="component">The colour component.</param>
    /// <param name="area">The area of the colour plane.</param>
    /// <param name="bitDepth">The bit depth of the colour component.</param>
    private static void AddToPicture(H265SliceContext context, ReadOnlySpan<int> residual, int component, BlockRect area, int bitDepth)
    {
        var picture = context.Picture;
        var plane = picture.PlaneOf(component);
        var stride = picture.StrideOf(component);
        var maximum = (1 << bitDepth) - 1;
        var limit = Vector128.Create(maximum);
        for (var row = 0; row < area.Height; row++)
        {
            var offset = ((area.Y + row) * stride) + area.X;
            var column = 0;
            if (Vector128.IsHardwareAccelerated)
            {
                var target = plane.AsSpan(offset, area.Width);
                var source = residual.Slice(row * area.Width, area.Width);
                for (; column + Lanes <= area.Width; column += Lanes)
                {
                    var samples = Vector128.Create((ReadOnlySpan<ushort>)target.Slice(column, Lanes));
                    var low = Vector128.WidenLower(samples).AsInt32() + Vector128.Create(source.Slice(column, HalfLanes));
                    var high = Vector128.WidenUpper(samples).AsInt32() + Vector128.Create(source.Slice(column + HalfLanes, HalfLanes));
                    low = Vector128.Min(Vector128.Max(low, Vector128<int>.Zero), limit);
                    high = Vector128.Min(Vector128.Max(high, Vector128<int>.Zero), limit);
                    Vector128.Narrow(low.AsUInt32(), high.AsUInt32()).CopyTo(target.Slice(column, Lanes));
                }
            }

            for (; column < area.Width; column++)
            {
                plane[offset + column] = (ushort)Math.Clamp(plane[offset + column] + residual[(row * area.Width) + column], 0, maximum);
            }
        }
    }
}
