// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>
/// Quarter sample motion compensation (ISO/IEC 14496-2 section 7.6.2.2). The half sample positions come from an eight tap filter whose
/// taps that fall outside the block are mirrored back into it; a quarter position averages the two nearest whole or half positions.
/// </summary>
internal static class Mpeg4QuarterPixel
{
    /// <summary>The bits the filtered sums are shifted right by.</summary>
    private const int FilterShift = 5;

    /// <summary>The offset that rounds a filtered sum to nearest.</summary>
    private const int RoundNearest = 16;

    /// <summary>The offset that rounds a filtered sum down when the rounding control bit is set.</summary>
    private const int RoundDown = 15;

    /// <summary>The weight of the two samples next to the position.</summary>
    private const int NearWeight = 20;

    /// <summary>The weight of the next two samples out.</summary>
    private const int MiddleWeight = 6;

    /// <summary>The weight of the third pair of samples out.</summary>
    private const int FarWeight = 3;

    /// <summary>The distance of the second tap on a side from the position.</summary>
    private const int MiddleReach = 2;

    /// <summary>The distance of the third tap on a side from the position.</summary>
    private const int OuterReach = 3;

    /// <summary>The distance of the fourth tap on a side from the position.</summary>
    private const int FarReach = 4;

    /// <summary>The fraction value of a whole sample position.</summary>
    private const int Whole = 0;

    /// <summary>The fraction value of a half sample position.</summary>
    private const int Half = 2;

    /// <summary>Predicts a block.</summary>
    /// <param name="window">The reference samples: one more column and row than the block, with a stride of one more than the block size.</param>
    /// <param name="blockSize">The block width and height, 8 or 16.</param>
    /// <param name="fraction">The position in quarter samples, each component from 0 to 3.</param>
    /// <param name="destination">The picture samples, starting at the block's first sample.</param>
    /// <param name="destinationStride">The distance between picture rows.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    /// <param name="scratch">The work buffers.</param>
    internal static void Predict(
        scoped ReadOnlySpan<byte> window,
        int blockSize,
        in Mpeg4Vector fraction,
        scoped Span<byte> destination,
        int destinationStride,
        Mpeg4Averaging averaging,
        Mpeg4QuarterScratch scratch)
    {
        var roundingDown = averaging == Mpeg4Averaging.PutRoundingDown;
        var settings = new Settings(blockSize, roundingDown ? RoundDown : RoundNearest, roundingDown ? 0 : 1);
        var result = scratch.Result.AsSpan(0, blockSize * blockSize);
        if (fraction.Y == Whole)
        {
            Row(window, settings, fraction.X, result, scratch);
        }
        else if (fraction.X == Whole)
        {
            Column(window, settings, fraction.Y, result, scratch);
        }
        else
        {
            Both(window, settings, fraction, result, scratch);
        }

        Store(result, destination, destinationStride, blockSize, averaging);
    }

    /// <summary>Predicts a position that is on a whole row of samples.</summary>
    /// <param name="window">The reference window.</param>
    /// <param name="settings">The block size and rounding.</param>
    /// <param name="fractionX">The horizontal quarter position.</param>
    /// <param name="result">Receives the prediction.</param>
    /// <param name="scratch">The work buffers.</param>
    private static void Row(scoped ReadOnlySpan<byte> window, in Settings settings, int fractionX, scoped Span<byte> result, Mpeg4QuarterScratch scratch)
    {
        var size = settings.Size;
        var stride = size + 1;
        if (fractionX == Whole)
        {
            CopyBlock(window, stride, result, size);
            return;
        }

        Horizontal(window, stride, fractionX == Half ? result : scratch.Half, size, size, settings.Rounder);
        if (fractionX != Half)
        {
            Blend(window[(fractionX >> 1)..], stride, scratch.Half, result, settings, size);
        }
    }

    /// <summary>Predicts a position that is on a whole column of samples.</summary>
    /// <param name="window">The reference window.</param>
    /// <param name="settings">The block size and rounding.</param>
    /// <param name="fractionY">The vertical quarter position.</param>
    /// <param name="result">Receives the prediction.</param>
    /// <param name="scratch">The work buffers.</param>
    private static void Column(scoped ReadOnlySpan<byte> window, in Settings settings, int fractionY, scoped Span<byte> result, Mpeg4QuarterScratch scratch)
    {
        var size = settings.Size;
        var stride = size + 1;
        Vertical(window, stride, fractionY == Half ? result : scratch.Half, size, size, settings.Rounder);
        if (fractionY != Half)
        {
            Blend(window[((fractionY >> 1) * stride)..], stride, scratch.Half, result, settings, size);
        }
    }

    /// <summary>Predicts a position that is off both the whole rows and the whole columns.</summary>
    /// <param name="window">The reference window.</param>
    /// <param name="settings">The block size and rounding.</param>
    /// <param name="fraction">The quarter position.</param>
    /// <param name="result">Receives the prediction.</param>
    /// <param name="scratch">The work buffers.</param>
    private static void Both(scoped ReadOnlySpan<byte> window, in Settings settings, in Mpeg4Vector fraction, scoped Span<byte> result, Mpeg4QuarterScratch scratch)
    {
        var size = settings.Size;
        var stride = size + 1;
        var halfRows = scratch.HalfHorizontal.AsSpan(0, stride * size);
        Horizontal(window, stride, halfRows, size, stride, settings.Rounder);
        if (fraction.X != Half)
        {
            // The horizontal half samples are averaged with the whole samples on their quarter side.
            Blend(window[(fraction.X >> 1)..], stride, halfRows, halfRows, settings, stride);
        }

        if (fraction.Y == Half)
        {
            Vertical(halfRows, size, result, size, size, settings.Rounder);
            return;
        }

        var halfBoth = scratch.HalfBoth.AsSpan(0, size * size);
        Vertical(halfRows, size, halfBoth, size, size, settings.Rounder);
        Blend(halfRows[((fraction.Y >> 1) * size)..], size, halfBoth, result, settings, size);
    }

    /// <summary>Filters rows of samples horizontally with the mirrored eight tap filter.</summary>
    /// <param name="source">The samples, with the block size plus one columns.</param>
    /// <param name="sourceStride">The distance between source rows.</param>
    /// <param name="destination">Receives the filtered samples.</param>
    /// <param name="size">The block width.</param>
    /// <param name="rows">The number of rows to filter.</param>
    /// <param name="rounder">The offset added before the sums are shifted.</param>
    private static void Horizontal(scoped ReadOnlySpan<byte> source, int sourceStride, scoped Span<byte> destination, int size, int rows, int rounder)
    {
        for (var row = 0; row < rows; row++)
        {
            var line = source.Slice(row * sourceStride, size + 1);
            for (var column = 0; column < size; column++)
            {
                destination[(row * size) + column] = Filter(line, 1, column, size, rounder);
            }
        }
    }

    /// <summary>Filters columns of samples vertically with the mirrored eight tap filter.</summary>
    /// <param name="source">The samples, with the block size plus one rows.</param>
    /// <param name="sourceStride">The distance between source rows.</param>
    /// <param name="destination">Receives the filtered samples.</param>
    /// <param name="size">The block height.</param>
    /// <param name="columns">The number of columns to filter.</param>
    /// <param name="rounder">The offset added before the sums are shifted.</param>
    private static void Vertical(scoped ReadOnlySpan<byte> source, int sourceStride, scoped Span<byte> destination, int size, int columns, int rounder)
    {
        for (var column = 0; column < columns; column++)
        {
            for (var row = 0; row < size; row++)
            {
                destination[(row * size) + column] = Filter(source[column..], sourceStride, row, size, rounder);
            }
        }
    }

    /// <summary>Applies the eight tap filter at one position, mirroring the taps that fall outside the window.</summary>
    /// <param name="samples">The samples, starting at the first sample of the line.</param>
    /// <param name="step">The distance between samples along the line.</param>
    /// <param name="position">The position of the sample before the half sample position.</param>
    /// <param name="size">The block size; the line holds one more sample.</param>
    /// <param name="rounder">The offset added before the sum is shifted.</param>
    /// <returns>The filtered sample.</returns>
    private static byte Filter(scoped ReadOnlySpan<byte> samples, int step, int position, int size, int rounder)
    {
        var near = samples[position * step] + samples[(position + 1) * step];
        var middle = samples[Mirror(position - 1, size) * step] + samples[Mirror(position + MiddleReach, size) * step];
        var outer = samples[Mirror(position - MiddleReach, size) * step] + samples[Mirror(position + OuterReach, size) * step];
        var far = samples[Mirror(position - OuterReach, size) * step] + samples[Mirror(position + FarReach, size) * step];
        var sum = (NearWeight * near) - (MiddleWeight * middle) + (FarWeight * outer) - far;
        return (byte)Math.Clamp((sum + rounder) >> FilterShift, 0, byte.MaxValue);
    }

    /// <summary>Folds a position back into a line of size plus one samples.</summary>
    /// <param name="position">The position, which may be outside the line.</param>
    /// <param name="size">The block size.</param>
    /// <returns>The position of the sample the tap reads instead.</returns>
    private static int Mirror(int position, int size)
    {
        if (position < 0)
        {
            return -position - 1;
        }

        return position > size ? (size << 1) + 1 - position : position;
    }

    /// <summary>Averages two blocks of samples; the second block and the destination have a stride of the block size.</summary>
    /// <param name="first">The first block.</param>
    /// <param name="firstStride">The distance between rows of the first block.</param>
    /// <param name="second">The second block.</param>
    /// <param name="destination">Receives the average.</param>
    /// <param name="settings">The block size and rounding.</param>
    /// <param name="rows">The number of rows to average.</param>
    private static void Blend(
        scoped ReadOnlySpan<byte> first,
        int firstStride,
        scoped ReadOnlySpan<byte> second,
        scoped Span<byte> destination,
        in Settings settings,
        int rows)
    {
        var width = settings.Size;
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var index = (row * width) + column;
                destination[index] = (byte)((first[(row * firstStride) + column] + second[index] + settings.Rounding) >> 1);
            }
        }
    }

    /// <summary>Copies the whole sample block out of a window.</summary>
    /// <param name="window">The reference window.</param>
    /// <param name="windowStride">The distance between window rows.</param>
    /// <param name="destination">Receives the block.</param>
    /// <param name="size">The block size.</param>
    private static void CopyBlock(scoped ReadOnlySpan<byte> window, int windowStride, scoped Span<byte> destination, int size)
    {
        for (var row = 0; row < size; row++)
        {
            window.Slice(row * windowStride, size).CopyTo(destination.Slice(row * size, size));
        }
    }

    /// <summary>Combines the prediction with the picture.</summary>
    /// <param name="result">The prediction.</param>
    /// <param name="destination">The picture samples.</param>
    /// <param name="destinationStride">The distance between picture rows.</param>
    /// <param name="size">The block size.</param>
    /// <param name="averaging">How to combine.</param>
    private static void Store(scoped ReadOnlySpan<byte> result, scoped Span<byte> destination, int destinationStride, int size, Mpeg4Averaging averaging)
    {
        for (var row = 0; row < size; row++)
        {
            var source = result.Slice(row * size, size);
            var target = destination.Slice(row * destinationStride, size);
            if (averaging == Mpeg4Averaging.Average)
            {
                for (var column = 0; column < size; column++)
                {
                    target[column] = (byte)((target[column] + source[column] + 1) >> 1);
                }
            }
            else
            {
                source.CopyTo(target);
            }
        }
    }

    /// <summary>The block size and the rounding of the interpolation.</summary>
    /// <param name="Size">The block width and height.</param>
    /// <param name="Rounder">The offset added to filtered sums.</param>
    /// <param name="Rounding">The offset added to the sum of two samples before it is halved.</param>
    private readonly record struct Settings(int Size, int Rounder, int Rounding);
}
