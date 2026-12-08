// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Forms the motion-compensated prediction of one 8 by 8 block (sections 11.3 to 11.5 and 17).</summary>
/// <remarks>
/// Each prediction reads a 12 by 12 window around the block from the reference picture, repeating edge samples for vectors
/// that point outside it. The loop filter, when enabled, smooths block edges inside the window, never in the reference.
/// Fractional positions use bilinear taps in eighths, or four-tap bicubic taps for luma when the stream asks for them.
/// A fractional position always interpolates from the whole-sample position below it.
/// </remarks>
internal static class Vp6Prediction
{
    /// <summary>The width and height of the prediction window.</summary>
    internal const int WindowSize = 12;

    /// <summary>The length of the window and filter work space.</summary>
    internal const int WindowLength = WindowArea + (IntermediateRows * Vp6Geometry.BlockSize);

    /// <summary>The filter mode that uses bilinear interpolation.</summary>
    internal const int BilinearFilter = 0;

    /// <summary>The filter mode that uses bicubic interpolation.</summary>
    internal const int BicubicFilter = 1;

    /// <summary>The filter mode that chooses per block from the vector length and block variance.</summary>
    internal const int AutomaticFilter = 2;

    /// <summary>The number of samples in the window.</summary>
    private const int WindowArea = WindowSize * WindowSize;

    /// <summary>The window offset of the block's first sample.</summary>
    private const int Margin = 2;

    /// <summary>The rows of horizontally filtered samples kept between two bicubic passes.</summary>
    private const int IntermediateRows = 11;

    /// <summary>The window index of the block's first sample.</summary>
    private const int Origin = (Margin * WindowSize) + Margin;

    /// <summary>The quarter-sample vector divisor for luma.</summary>
    private const int LumaDivisor = 4;

    /// <summary>The eighth-sample vector divisor for chroma.</summary>
    private const int ChromaDivisor = 8;

    /// <summary>The eighths in a luma quarter sample.</summary>
    private const int EighthsPerQuarter = 2;

    /// <summary>The number of bicubic taps.</summary>
    private const int Taps = 4;

    /// <summary>The number of filter phases per set.</summary>
    private const int Phases = 8;

    /// <summary>The bicubic rounding.</summary>
    private const int BicubicRounding = 64;

    /// <summary>The bicubic shift.</summary>
    private const int BicubicShift = 7;

    /// <summary>The bilinear weight total.</summary>
    private const int BilinearTotal = 8;

    /// <summary>The bilinear rounding.</summary>
    private const int BilinearRounding = 4;

    /// <summary>The bilinear shift.</summary>
    private const int BilinearShift = 3;

    /// <summary>The distance between the rows and columns sampled for the variance.</summary>
    private const int VarianceStep = 2;

    /// <summary>The variance scale applied to the sum of squares of the sixteen sampled points.</summary>
    private const int VarianceScale = 16;

    /// <summary>The shift of the variance.</summary>
    private const int VarianceShift = 8;

    /// <summary>The index of the third bicubic tap.</summary>
    private const int ThirdTap = 2;

    /// <summary>The index of the fourth bicubic tap.</summary>
    private const int FourthTap = 3;

    /// <summary>Predicts one block into the current picture.</summary>
    /// <param name="stream">The stream settings and work space.</param>
    /// <param name="block">The block and where it goes.</param>
    /// <param name="reference">The reference plane.</param>
    /// <param name="destination">The current plane.</param>
    internal static void Predict(Vp6Stream stream, in Vp6BlockTarget block, ReadOnlySpan<byte> reference, Span<byte> destination)
    {
        var divisor = block.Plane == 0 ? LumaDivisor : ChromaDivisor;
        var wholeX = block.VectorX / divisor;
        var wholeY = block.VectorY / divisor;
        var work = stream.Window.AsSpan();
        var window = work[..WindowArea];
        FillWindow(window, reference, block, wholeX, wholeY);
        if (stream.UsesLoopFilter)
        {
            Vp6LoopFilter.Filter(window, stream.LoopFilterLimit, wholeX, wholeY);
        }

        var fractionX = block.VectorX & (divisor - 1);
        var fractionY = block.VectorY & (divisor - 1);
        if (fractionX == 0 && fractionY == 0)
        {
            Copy(window, destination, block.Offset, block.Stride);
            return;
        }

        Interpolate(stream, block, new(fractionX, fractionY), destination);
    }

    /// <summary>Interpolates a block at a fractional position from the prepared window.</summary>
    /// <param name="stream">The stream settings and work space.</param>
    /// <param name="block">The block and where it goes.</param>
    /// <param name="fraction">The fractional part of the vector, in the plane's vector units.</param>
    /// <param name="destination">The current plane.</param>
    private static void Interpolate(Vp6Stream stream, in Vp6BlockTarget block, Vp6Eighths fraction, Span<byte> destination)
    {
        var work = stream.Window.AsSpan();
        var isLuma = block.Plane == 0;
        var startX = fraction.X != 0 && block.VectorX < 0 ? 1 : 0;
        var startY = fraction.Y != 0 && block.VectorY < 0 ? WindowSize : 0;
        var start = Origin - startX - startY;
        var scale = isLuma ? EighthsPerQuarter : 1;
        var eighths = new Vp6Eighths(fraction.X * scale, fraction.Y * scale);
        if (isLuma && UsesBicubic(stream, block, work[..WindowArea]))
        {
            Bicubic(work, start, Vp6Tables.BicubicFilters.Slice(stream.FilterSet * Phases * Taps, Phases * Taps), eighths, destination, block);
            return;
        }

        Bilinear(work, start, eighths, destination, block);
    }

    /// <summary>Decides whether a luma block uses the bicubic filter.</summary>
    /// <param name="stream">The stream settings.</param>
    /// <param name="block">The block.</param>
    /// <param name="window">The prediction window.</param>
    /// <returns>Whether to use the bicubic filter.</returns>
    private static bool UsesBicubic(Vp6Stream stream, in Vp6BlockTarget block, ReadOnlySpan<byte> window)
    {
        if (stream.FilterMode != AutomaticFilter)
        {
            return stream.FilterMode == BicubicFilter;
        }

        // Automatic mode always comes with a length limit of at least two.
        var longest = stream.LongestBicubicVector;
        if (Math.Abs(block.VectorX) > longest || Math.Abs(block.VectorY) > longest)
        {
            return false;
        }

        return stream.VarianceThreshold == 0 || Variance(window) >= stream.VarianceThreshold;
    }

    /// <summary>Measures the variance of every other sample in every other row of the unshifted block.</summary>
    /// <param name="window">The prediction window.</param>
    /// <returns>The variance measure.</returns>
    private static int Variance(ReadOnlySpan<byte> window)
    {
        var sum = 0;
        var squares = 0;
        for (var row = 0; row < Vp6Geometry.BlockSize; row += VarianceStep)
        {
            for (var column = 0; column < Vp6Geometry.BlockSize; column += VarianceStep)
            {
                int sample = window[Origin + (row * WindowSize) + column];
                sum += sample;
                squares += sample * sample;
            }
        }

        return ((VarianceScale * squares) - (sum * sum)) >> VarianceShift;
    }

    /// <summary>Copies the window around the block's whole-sample position, repeating the reference's edge samples.</summary>
    /// <param name="window">The window.</param>
    /// <param name="reference">The reference plane.</param>
    /// <param name="block">The block.</param>
    /// <param name="wholeX">The whole-sample horizontal offset.</param>
    /// <param name="wholeY">The whole-sample vertical offset, in picture rows.</param>
    private static void FillWindow(Span<byte> window, ReadOnlySpan<byte> reference, in Vp6BlockTarget block, int wholeX, int wholeY)
    {
        var left = block.X + wholeX - Margin;
        var lastColumn = block.PlaneWidth - 1;
        var lastRow = block.PlaneHeight - 1;
        var inside = left >= 0 && left + WindowSize <= block.PlaneWidth;
        for (var row = 0; row < WindowSize; row++)
        {
            var sourceRow = Math.Clamp(block.Y + wholeY + (block.RowStep * (row - Margin)), 0, lastRow);
            var source = reference.Slice(sourceRow * block.PlaneWidth, block.PlaneWidth);
            var target = window.Slice(row * WindowSize, WindowSize);
            if (inside)
            {
                source.Slice(left, WindowSize).CopyTo(target);
                continue;
            }

            for (var column = 0; column < WindowSize; column++)
            {
                target[column] = source[Math.Clamp(left + column, 0, lastColumn)];
            }
        }
    }

    /// <summary>Copies the block from the window.</summary>
    /// <param name="window">The window.</param>
    /// <param name="destination">The current plane.</param>
    /// <param name="offset">The block's first sample in the plane.</param>
    /// <param name="stride">The distance between the block's rows.</param>
    private static void Copy(ReadOnlySpan<byte> window, Span<byte> destination, int offset, int stride)
    {
        for (var row = 0; row < Vp6Geometry.BlockSize; row++)
        {
            window.Slice(Origin + (row * WindowSize), Vp6Geometry.BlockSize).CopyTo(destination.Slice(offset + (row * stride), Vp6Geometry.BlockSize));
        }
    }

    /// <summary>Interpolates with the four-tap filters, in one direction or both.</summary>
    /// <param name="work">The window followed by work space for the horizontal pass.</param>
    /// <param name="start">The window index of the whole-sample position below the block.</param>
    /// <param name="filters">The eight phases of four taps of the stream's filter set.</param>
    /// <param name="eighths">The fractions in eighths.</param>
    /// <param name="destination">The current plane.</param>
    /// <param name="block">The block.</param>
    private static void Bicubic(Span<byte> work, int start, ReadOnlySpan<short> filters, Vp6Eighths eighths, Span<byte> destination, in Vp6BlockTarget block)
    {
        var window = work[..WindowArea];
        var horizontal = filters.Slice(eighths.X * Taps, Taps);
        var vertical = filters.Slice(eighths.Y * Taps, Taps);
        if (eighths.Y == 0)
        {
            FourTap(window, new(start, WindowSize, 1, Vp6Geometry.BlockSize), horizontal, destination, block.Offset, block.Stride);
        }
        else if (eighths.X == 0)
        {
            FourTap(window, new(start, WindowSize, WindowSize, Vp6Geometry.BlockSize), vertical, destination, block.Offset, block.Stride);
        }
        else
        {
            var intermediate = work[WindowArea..];
            FourTap(window, new(start - WindowSize, WindowSize, 1, IntermediateRows), horizontal, intermediate, 0, Vp6Geometry.BlockSize);
            var pass = new Vp6TapPass(Vp6Geometry.BlockSize, Vp6Geometry.BlockSize, Vp6Geometry.BlockSize, Vp6Geometry.BlockSize);
            FourTap(intermediate, pass, vertical, destination, block.Offset, block.Stride);
        }
    }

    /// <summary>Applies four taps along one direction to eight columns.</summary>
    /// <param name="source">The samples.</param>
    /// <param name="pass">Where the pass reads.</param>
    /// <param name="taps">The four taps.</param>
    /// <param name="destination">The output.</param>
    /// <param name="offset">The first output sample.</param>
    /// <param name="stride">The distance between output rows.</param>
    private static void FourTap(ReadOnlySpan<byte> source, Vp6TapPass pass, ReadOnlySpan<short> taps, Span<byte> destination, int offset, int stride)
    {
        var first = taps[0];
        var second = taps[1];
        var third = taps[ThirdTap];
        var fourth = taps[FourthTap];
        var step = pass.Step;
        for (var row = 0; row < pass.Rows; row++)
        {
            var input = pass.Start + (row * pass.SourceStride);
            var output = destination.Slice(offset + (row * stride), Vp6Geometry.BlockSize);
            for (var column = 0; column < Vp6Geometry.BlockSize; column++)
            {
                var at = input + column;
                var value = (source[at - step] * first) + (source[at] * second) + (source[at + step] * third) + (source[at + step + step] * fourth);
                output[column] = (byte)Math.Clamp((value + BicubicRounding) >> BicubicShift, byte.MinValue, byte.MaxValue);
            }
        }
    }

    /// <summary>Interpolates with the two-tap filters, in one direction or both.</summary>
    /// <param name="work">The window followed by work space for the horizontal pass.</param>
    /// <param name="start">The window index of the whole-sample position below the block.</param>
    /// <param name="eighths">The fractions in eighths.</param>
    /// <param name="destination">The current plane.</param>
    /// <param name="block">The block.</param>
    private static void Bilinear(Span<byte> work, int start, Vp6Eighths eighths, Span<byte> destination, in Vp6BlockTarget block)
    {
        var window = work[..WindowArea];
        if (eighths.Y == 0)
        {
            TwoTap(window, new(start, WindowSize, 1, Vp6Geometry.BlockSize), eighths.X, destination, block.Offset, block.Stride);
        }
        else if (eighths.X == 0)
        {
            TwoTap(window, new(start, WindowSize, WindowSize, Vp6Geometry.BlockSize), eighths.Y, destination, block.Offset, block.Stride);
        }
        else
        {
            var intermediate = work[WindowArea..];
            TwoTap(window, new(start, WindowSize, 1, Vp6Geometry.BlockSize + 1), eighths.X, intermediate, 0, Vp6Geometry.BlockSize);
            var pass = new Vp6TapPass(0, Vp6Geometry.BlockSize, Vp6Geometry.BlockSize, Vp6Geometry.BlockSize);
            TwoTap(intermediate, pass, eighths.Y, destination, block.Offset, block.Stride);
        }
    }

    /// <summary>Applies two taps along one direction to eight columns.</summary>
    /// <param name="source">The samples.</param>
    /// <param name="pass">Where the pass reads.</param>
    /// <param name="eighths">The fraction in eighths.</param>
    /// <param name="destination">The output.</param>
    /// <param name="offset">The first output sample.</param>
    /// <param name="stride">The distance between output rows.</param>
    private static void TwoTap(ReadOnlySpan<byte> source, Vp6TapPass pass, int eighths, Span<byte> destination, int offset, int stride)
    {
        var near = BilinearTotal - eighths;
        for (var row = 0; row < pass.Rows; row++)
        {
            var input = pass.Start + (row * pass.SourceStride);
            var output = destination.Slice(offset + (row * stride), Vp6Geometry.BlockSize);
            for (var column = 0; column < Vp6Geometry.BlockSize; column++)
            {
                var at = input + column;
                output[column] = (byte)(((source[at] * near) + (source[at + pass.Step] * eighths) + BilinearRounding) >> BilinearShift);
            }
        }
    }
}
