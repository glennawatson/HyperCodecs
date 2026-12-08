// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Interpolates samples of a reference picture at fractional positions (clause 8.4.2.2 of ITU-T H.264).</summary>
internal static class H264FullInterpolation
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The count four: a weight, a shift or a distance of four, such as the width of a 4x4 block.</summary>
    private const int Fourfold = 4;

    /// <summary>The count five: a weight or shift of five.</summary>
    private const int Fivefold = 5;

    /// <summary>The samples the luma filter reads before the sample it computes.</summary>
    private const int Before = 2;

    /// <summary>The samples the luma filter needs around a block in total.</summary>
    private const int Border = 5;

    /// <summary>The rounding added to a half sample before it drops its filter bits.</summary>
    private const int HalfRounding = 16;

    /// <summary>The bits a half sample drops.</summary>
    private const int HalfShift = 5;

    /// <summary>The rounding added to the centre sample.</summary>
    private const int CentreRounding = 512;

    /// <summary>The bits the centre sample drops.</summary>
    private const int CentreShift = 10;

    /// <summary>The weight of the two samples next to the one computed, in the six tap filter.</summary>
    private const int InnerTap = 20;

    /// <summary>The weight of the next two samples, in the six tap filter.</summary>
    private const int OuterTap = 5;

    /// <summary>The width of a position in eighths, for chroma.</summary>
    private const int Eighth = 8;

    /// <summary>The rounding added to a chroma sample.</summary>
    private const int ChromaRounding = 32;

    /// <summary>The bits a chroma sample drops.</summary>
    private const int ChromaShift = 6;

    /// <summary>Predicts a block of luma, or of chroma coded like luma, at a quarter sample position.</summary>
    /// <param name="work">The scratch memory.</param>
    /// <param name="plane">The reference plane.</param>
    /// <param name="area">The block: its first sample in whole samples, with the whole part of the motion vector added, and its size.</param>
    /// <param name="fractionX">The horizontal fraction in quarter samples.</param>
    /// <param name="fractionY">The vertical fraction in quarter samples.</param>
    /// <param name="maximum">The largest sample value.</param>
    /// <param name="result">Receives width times height samples.</param>
    internal static void Luma(H264FullWork work, Plane plane, H264FullArea area, int fractionX, int fractionY, int maximum, int[] result)
    {
        var width = area.Width;
        var stride = width + Border;
        var window = work.Reference;
        for (var row = 0; row < area.Height + Border; row++)
        {
            var line = plane.Offset + (Math.Clamp(area.Y + row - Before, 0, plane.Height - 1) * plane.Stride);
            for (var column = 0; column < stride; column++)
            {
                window[(row * stride) + column] = plane.Samples[line + Math.Clamp(area.X + column - Before, 0, plane.Width - 1)];
            }
        }

        for (var row = 0; row < area.Height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                result[(row * width) + column] = Position(window, stride, column, row, fractionX, fractionY, maximum);
            }
        }
    }

    /// <summary>Predicts a block of chroma at an eighth sample position by bilinear interpolation.</summary>
    /// <param name="plane">The reference plane.</param>
    /// <param name="area">The block: its first sample in whole samples, and its size.</param>
    /// <param name="fractionX">The horizontal fraction in eighths.</param>
    /// <param name="fractionY">The vertical fraction in eighths.</param>
    /// <param name="result">Receives width times height samples.</param>
    internal static void Chroma(Plane plane, H264FullArea area, int fractionX, int fractionY, int[] result)
    {
        var width = area.Width;
        for (var row = 0; row < area.Height; row++)
        {
            var upper = plane.Offset + (Math.Clamp(area.Y + row, 0, plane.Height - 1) * plane.Stride);
            var lower = plane.Offset + (Math.Clamp(area.Y + row + 1, 0, plane.Height - 1) * plane.Stride);
            for (var column = 0; column < width; column++)
            {
                var left = Math.Clamp(area.X + column, 0, plane.Width - 1);
                var right = Math.Clamp(area.X + column + 1, 0, plane.Width - 1);
                var value = ((Eighth - fractionX) * (Eighth - fractionY) * plane.Samples[upper + left])
                    + (fractionX * (Eighth - fractionY) * plane.Samples[upper + right])
                    + ((Eighth - fractionX) * fractionY * plane.Samples[lower + left])
                    + (fractionX * fractionY * plane.Samples[lower + right]);
                result[(row * width) + column] = (value + ChromaRounding) >> ChromaShift;
            }
        }
    }

    /// <summary>Gets the sample at a quarter position inside the window of reference samples.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <param name="fractionX">The horizontal fraction.</param>
    /// <param name="fractionY">The vertical fraction.</param>
    /// <param name="maximum">The largest sample value.</param>
    /// <returns>The sample.</returns>
    private static int Position(int[] window, int stride, int x, int y, int fractionX, int fractionY, int maximum)
    {
        var whole = At(window, stride, x, y);
        if (fractionX == 0 && fractionY == 0)
        {
            return whole;
        }

        if (fractionY == 0)
        {
            var half = HorizontalHalf(window, stride, x, y, maximum);
            return fractionX == Twice ? half : (half + At(window, stride, x + (fractionX >> 1), y) + 1) >> 1;
        }

        if (fractionX == 0)
        {
            var half = VerticalHalf(window, stride, x, y, maximum);
            return fractionY == Twice ? half : (half + At(window, stride, x, y + (fractionY >> 1)) + 1) >> 1;
        }

        if (fractionX == Twice || fractionY == Twice)
        {
            return CentreBased(window, stride, x, y, fractionX, fractionY, maximum);
        }

        // Both fractions are odd: the sample is the average of a horizontal and a vertical half sample next to it.
        var horizontal = HorizontalHalf(window, stride, x, y + (fractionY >> 1), maximum);
        var vertical = VerticalHalf(window, stride, x + (fractionX >> 1), y, maximum);
        return (horizontal + vertical + 1) >> 1;
    }

    /// <summary>Gets a sample at a position that has a half sample in one direction and a quarter in the other.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="fractionX">The horizontal fraction.</param>
    /// <param name="fractionY">The vertical fraction.</param>
    /// <param name="maximum">The largest sample value.</param>
    /// <returns>The sample.</returns>
    private static int CentreBased(int[] window, int stride, int x, int y, int fractionX, int fractionY, int maximum)
    {
        var centre = Centre(window, stride, x, y, maximum);
        if (fractionX == Twice && fractionY == Twice)
        {
            return centre;
        }

        if (fractionX == Twice)
        {
            var horizontal = HorizontalHalf(window, stride, x, y + (fractionY >> 1), maximum);
            return (centre + horizontal + 1) >> 1;
        }

        var vertical = VerticalHalf(window, stride, x + (fractionX >> 1), y, maximum);
        return (centre + vertical + 1) >> 1;
    }

    /// <summary>Gets a whole sample of the window.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <returns>The sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int At(int[] window, int stride, int x, int y) => window[((y + Before) * stride) + x + Before];

    /// <summary>Applies the six tap filter along a row, without rounding.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <returns>The filtered value.</returns>
    private static int HorizontalTaps(int[] window, int stride, int x, int y)
    {
        var start = ((y + Before) * stride) + x;
        var outer = window[start] + window[start + Fivefold];
        var middle = (InnerTap * (window[start + Twice] + window[start + Thrice])) - (OuterTap * (window[start + 1] + window[start + Fourfold]));
        return outer + middle;
    }

    /// <summary>Applies the six tap filter down a column, without rounding.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <returns>The filtered value.</returns>
    private static int VerticalTaps(int[] window, int stride, int x, int y)
    {
        var start = (y * stride) + x + Before;
        var outer = window[start] + window[start + (Fivefold * stride)];
        var inner = window[start + (Twice * stride)] + window[start + (Thrice * stride)];
        var near = window[start + stride] + window[start + (Fourfold * stride)];
        return outer + (InnerTap * inner) - (OuterTap * near);
    }

    /// <summary>Gets the half sample to the right of a position.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <param name="maximum">The largest sample value.</param>
    /// <returns>The sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int HorizontalHalf(int[] window, int stride, int x, int y, int maximum) =>
        Math.Clamp((HorizontalTaps(window, stride, x, y) + HalfRounding) >> HalfShift, 0, maximum);

    /// <summary>Gets the half sample below a position.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <param name="maximum">The largest sample value.</param>
    /// <returns>The sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int VerticalHalf(int[] window, int stride, int x, int y, int maximum) =>
        Math.Clamp((VerticalTaps(window, stride, x, y) + HalfRounding) >> HalfShift, 0, maximum);

    /// <summary>Gets the sample half way across and half way down from a position.</summary>
    /// <param name="window">The window.</param>
    /// <param name="stride">The width of the window.</param>
    /// <param name="x">The column inside the block.</param>
    /// <param name="y">The row inside the block.</param>
    /// <param name="maximum">The largest sample value.</param>
    /// <returns>The sample.</returns>
    private static int Centre(int[] window, int stride, int x, int y, int maximum)
    {
        var sum = HorizontalTaps(window, stride, x, y - Before)
            - (OuterTap * HorizontalTaps(window, stride, x, y - 1))
            + (InnerTap * HorizontalTaps(window, stride, x, y))
            + (InnerTap * HorizontalTaps(window, stride, x, y + 1))
            - (OuterTap * HorizontalTaps(window, stride, x, y + Before))
            + HorizontalTaps(window, stride, x, y + Thrice);
        return Math.Clamp((sum + CentreRounding) >> CentreShift, 0, maximum);
    }

    /// <summary>Describes where the samples of a reference plane are.</summary>
    /// <param name="Samples">The samples of the frame plane.</param>
    /// <param name="Offset">The index of the first sample of the picture, which is one line down for a bottom field.</param>
    /// <param name="Stride">The distance between lines of the picture.</param>
    /// <param name="Width">The width of the picture.</param>
    /// <param name="Height">The height of the picture in lines.</param>
    internal readonly record struct Plane(ushort[] Samples, int Offset, int Stride, int Width, int Height);
}
