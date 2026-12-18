// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Predicts blocks from their neighbouring samples (clause 8.3 of ITU-T H.264).</summary>
internal static class H264FullIntraPredictor
{
    /// <summary>The vertical prediction mode of 4x4 and 8x8 blocks.</summary>
    internal const int Vertical = 0;

    /// <summary>The horizontal prediction mode of 4x4 and 8x8 blocks.</summary>
    internal const int Horizontal = 1;

    /// <summary>The average prediction mode of 4x4 and 8x8 blocks.</summary>
    internal const int Average = 2;

    /// <summary>The vertical prediction mode of Intra16x16 macroblocks.</summary>
    internal const int Vertical16x16 = 0;

    /// <summary>The horizontal prediction mode of Intra16x16 macroblocks.</summary>
    internal const int Horizontal16x16 = 1;

    /// <summary>The average prediction mode of Intra16x16 macroblocks.</summary>
    internal const int Average16x16 = 2;

    /// <summary>The average prediction mode of chroma.</summary>
    internal const int AverageChroma = 0;

    /// <summary>The horizontal prediction mode of chroma.</summary>
    internal const int HorizontalChroma = 1;

    /// <summary>The vertical prediction mode of chroma.</summary>
    internal const int VerticalChroma = 2;

    /// <summary>The factor of the plane prediction for blocks that are 8 samples wide or high.</summary>
    private const int SmallPlaneFactor = 34;

    /// <summary>The weight of the corner samples and the rounding of the plane prediction, which are the same number.</summary>
    private const int PlaneScale = 16;

    /// <summary>The rounding of the gradients of the plane prediction.</summary>
    private const int PlaneFactorRounding = 32;

    /// <summary>The count six: the shift of the gradients of the plane prediction.</summary>
    private const int Sixfold = 6;

    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The count four: a weight, a shift or a distance of four, such as the width of a 4x4 block.</summary>
    private const int Fourfold = 4;

    /// <summary>The count five: a weight or shift of five.</summary>
    private const int Fivefold = 5;

    /// <summary>The diagonal down left mode.</summary>
    private const int DiagonalDownLeft = 3;

    /// <summary>The diagonal down right mode.</summary>
    private const int DiagonalDownRight = 4;

    /// <summary>The vertical right mode.</summary>
    private const int VerticalRight = 5;

    /// <summary>The horizontal down mode.</summary>
    private const int HorizontalDown = 6;

    /// <summary>The vertical left mode.</summary>
    private const int VerticalLeft = 7;

    /// <summary>Predicts a 4x4 or 8x8 block into the frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="edge">The neighbouring samples, which the call may change for 8x8 blocks.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="x">The column of the block in the macroblock.</param>
    /// <param name="y">The row of the block in the macroblock.</param>
    /// <param name="size">The width of the block, 4 or 8.</param>
    /// <param name="mode">The prediction mode.</param>
    internal static void PredictBlock(H264FullSlice slice, H264FullEdge edge, int plane, int x, int y, int size, int mode)
    {
        var bitDepth = slice.BitDepth(plane);
        PrepareEdge(edge, size, bitDepth);
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(H264FullNeighbours.FramePlane(slice, plane));
        var origin = geometry.Base + (y * geometry.Step) + x;
        if (mode == Average)
        {
            Fill(samples, origin, geometry.Step, size, AverageValue(edge, size, bitDepth));
            return;
        }

        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                samples[origin + (row * geometry.Step) + column] = (ushort)DirectionalValue(edge, mode, column, row, size);
            }
        }
    }

    /// <summary>Predicts an Intra16x16 macroblock plane into the frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="mode">The prediction mode.</param>
    internal static void PredictWhole(H264FullSlice slice, H264FullEdge edge, int plane, int mode)
    {
        var bitDepth = slice.BitDepth(plane);
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(H264FullNeighbours.FramePlane(slice, plane));
        const int size = H264FullTables.MacroblockSize;
        switch (mode)
        {
            case Vertical16x16:
                {
                    CopyColumns(samples, geometry, edge.Top, size, size);
                    break;
                }

            case Horizontal16x16:
                {
                    CopyRows(samples, geometry, edge.Left, size, size);
                    break;
                }

            case Average16x16:
                {
                    Fill(samples, geometry.Base, geometry.Step, size, AverageValue(edge, size, bitDepth));
                    break;
                }

            default:
                {
                    PlanePrediction(samples, geometry, edge, size, size, (1 << bitDepth) - 1);
                    break;
                }
        }
    }

    /// <summary>Predicts the chroma of a macroblock with subsampled chroma into the frame.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="edge">The neighbouring samples of the whole chroma block.</param>
    /// <param name="plane">The chroma plane, 1 or 2.</param>
    /// <param name="mode">The chroma prediction mode.</param>
    internal static void PredictChroma(H264FullSlice slice, H264FullEdge edge, int plane, int mode)
    {
        var geometry = H264FullNeighbours.GeometryOf(slice, plane, slice.Macroblock.Address);
        var samples = slice.Frame.Plane(plane);
        var width = slice.ChromaMacroblockWidth;
        var height = slice.ChromaMacroblockHeight;
        switch (mode)
        {
            case AverageChroma:
                {
                    ChromaAverage(slice, edge, plane, geometry, samples);
                    break;
                }

            case HorizontalChroma:
                {
                    CopyRows(samples, geometry, edge.Left, width, height);
                    break;
                }

            case VerticalChroma:
                {
                    CopyColumns(samples, geometry, edge.Top, width, height);
                    break;
                }

            default:
                {
                    PlanePrediction(samples, geometry, edge, width, height, slice.MaxSample(plane));
                    break;
                }
        }
    }

    /// <summary>Works out the smoothed corner sample of an 8x8 block.</summary>
    /// <param name="edge">The neighbouring samples, before they are smoothed.</param>
    /// <param name="corner">The corner sample.</param>
    /// <returns>The smoothed corner, which is the corner itself when it is not available.</returns>
    internal static int FilteredCorner(H264FullEdge edge, int corner)
    {
        if (!edge.HasCorner)
        {
            return corner;
        }

        if (edge.HasTop && edge.HasLeft)
        {
            return Smooth(edge.Top[0], corner, edge.Left[0]);
        }

        if (edge.HasTop)
        {
            return ((Thrice * corner) + edge.Top[0] + Twice) >> 2;
        }

        return edge.HasLeft ? ((Thrice * corner) + edge.Left[0] + Twice) >> 2 : corner;
    }

    /// <summary>Predicts each 4x4 block of the chroma from the average of its own neighbours (clause 8.3.4.1 to 8.3.4.3).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="edge">A scratch edge.</param>
    /// <param name="plane">The chroma plane.</param>
    /// <param name="geometry">Where the macroblock lies in the plane.</param>
    /// <param name="samples">The samples of the plane.</param>
    private static void ChromaAverage(H264FullSlice slice, H264FullEdge edge, int plane, H264FullGeometry geometry, ushort[] samples)
    {
        var bitDepth = slice.BitDepth(plane);
        var width = slice.ChromaMacroblockWidth;
        var height = slice.ChromaMacroblockHeight;
        for (var y = 0; y < height; y += H264FullTables.BlockSize)
        {
            for (var x = 0; x < width; x += H264FullTables.BlockSize)
            {
                var topSum = Sum(edge.Top.AsSpan(x), H264FullTables.BlockSize);
                var leftSum = Sum(edge.Left.AsSpan(y), H264FullTables.BlockSize);
                var value = ChromaAverageValue(edge, x > 0, y > 0, topSum, leftSum, bitDepth);
                Fill(samples, geometry.Base + (y * geometry.Step) + x, geometry.Step, H264FullTables.BlockSize, value);
            }
        }
    }

    /// <summary>Works out the prediction of one 4x4 block of chroma from the sums of its neighbours.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="notFirstColumn">Whether the block is not in the first column of blocks.</param>
    /// <param name="notFirstRow">Whether the block is not in the first row of blocks.</param>
    /// <param name="topSum">The sum of the four samples above the block.</param>
    /// <param name="leftSum">The sum of the four samples left of the block.</param>
    /// <param name="bitDepth">The bit depth of the samples.</param>
    /// <returns>The value.</returns>
    private static int ChromaAverageValue(H264FullEdge edge, bool notFirstColumn, bool notFirstRow, int topSum, int leftSum, int bitDepth)
    {
        var fromTop = (topSum + Twice) >> 2;
        var fromLeft = (leftSum + Twice) >> 2;
        var fallback = 1 << (bitDepth - 1);
        if (notFirstColumn == notFirstRow)
        {
            return edge.HasTop && edge.HasLeft ? (topSum + leftSum + H264FullTables.BlockSize) >> Thrice : FirstAvailable(edge.HasLeft, fromLeft, edge.HasTop, fromTop, fallback);
        }

        return notFirstColumn ? FirstAvailable(edge.HasTop, fromTop, edge.HasLeft, fromLeft, fallback) : FirstAvailable(edge.HasLeft, fromLeft, edge.HasTop, fromTop, fallback);
    }

    /// <summary>Picks the first value that is available, or a fallback when neither is.</summary>
    /// <param name="hasFirst">Whether the first value is available.</param>
    /// <param name="first">The first value.</param>
    /// <param name="hasSecond">Whether the second value is available.</param>
    /// <param name="second">The second value.</param>
    /// <param name="fallback">The value when neither is available.</param>
    /// <returns>The pick.</returns>
    private static int FirstAvailable(bool hasFirst, int first, bool hasSecond, int second, int fallback)
    {
        if (hasFirst)
        {
            return first;
        }

        return hasSecond ? second : fallback;
    }

    /// <summary>Predicts a block with the plane mode (clauses 8.3.3.4 and 8.3.4.4).</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="geometry">Where the macroblock lies in the plane.</param>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="width">The width of the block.</param>
    /// <param name="height">The height of the block.</param>
    /// <param name="maximum">The largest sample value.</param>
    private static void PlanePrediction(ushort[] samples, H264FullGeometry geometry, H264FullEdge edge, int width, int height, int maximum)
    {
        var halfWidth = width >> 1;
        var halfHeight = height >> 1;
        var horizontal = 0;
        for (var index = 0; index < halfWidth; index++)
        {
            var before = halfWidth - Twice - index;
            horizontal += (index + 1) * (edge.Top[halfWidth + index] - (before >= 0 ? edge.Top[before] : edge.Corner));
        }

        var vertical = 0;
        for (var index = 0; index < halfHeight; index++)
        {
            var before = halfHeight - Twice - index;
            vertical += (index + 1) * (edge.Left[halfHeight + index] - (before >= 0 ? edge.Left[before] : edge.Corner));
        }

        var horizontalFactor = width == H264FullTables.MacroblockSize ? Fivefold : SmallPlaneFactor;
        var verticalFactor = height == H264FullTables.MacroblockSize ? Fivefold : SmallPlaneFactor;
        var origin = PlaneScale * (edge.Left[height - 1] + edge.Top[width - 1]);
        var b = ((horizontalFactor * horizontal) + PlaneFactorRounding) >> Sixfold;
        var c = ((verticalFactor * vertical) + PlaneFactorRounding) >> Sixfold;
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var value = (origin + (b * (column - halfWidth + 1)) + (c * (row - halfHeight + 1)) + PlaneScale) >> Fivefold;
                samples[geometry.Base + (row * geometry.Step) + column] = (ushort)Math.Clamp(value, 0, maximum);
            }
        }
    }

    /// <summary>Copies the row of samples above the block into every row of the block.</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="geometry">Where the macroblock lies.</param>
    /// <param name="top">The samples above.</param>
    /// <param name="width">The width of the block.</param>
    /// <param name="height">The height of the block.</param>
    private static void CopyColumns(ushort[] samples, H264FullGeometry geometry, int[] top, int width, int height)
    {
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                samples[geometry.Base + (row * geometry.Step) + column] = (ushort)top[column];
            }
        }
    }

    /// <summary>Copies the sample left of each row of the block along the row.</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="geometry">Where the macroblock lies.</param>
    /// <param name="left">The samples to the left.</param>
    /// <param name="width">The width of the block.</param>
    /// <param name="height">The height of the block.</param>
    private static void CopyRows(ushort[] samples, H264FullGeometry geometry, int[] left, int width, int height)
    {
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                samples[geometry.Base + (row * geometry.Step) + column] = (ushort)left[row];
            }
        }
    }

    /// <summary>Fills a square block with one value.</summary>
    /// <param name="samples">The samples of the plane.</param>
    /// <param name="origin">The index of the block's first sample.</param>
    /// <param name="step">The distance between rows.</param>
    /// <param name="size">The width and height of the block.</param>
    /// <param name="value">The value.</param>
    private static void Fill(ushort[] samples, int origin, int step, int size, int value)
    {
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                samples[origin + (row * step) + column] = (ushort)value;
            }
        }
    }

    /// <summary>Gets the average prediction of a square block.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="size">The width of the block.</param>
    /// <param name="bitDepth">The bit depth of the samples.</param>
    /// <returns>The value.</returns>
    private static int AverageValue(H264FullEdge edge, int size, int bitDepth)
    {
        var shift = AverageShift(size);
        if (edge.HasTop && edge.HasLeft)
        {
            return (Sum(edge.Top, size) + Sum(edge.Left, size) + size) >> (shift + 1);
        }

        var fromLeft = (Sum(edge.Left, size) + (size >> 1)) >> shift;
        var fromTop = (Sum(edge.Top, size) + (size >> 1)) >> shift;
        return FirstAvailable(edge.HasLeft, fromLeft, edge.HasTop, fromTop, 1 << (bitDepth - 1));
    }

    /// <summary>Gets the shift that divides the sum of the neighbours of a block by their count.</summary>
    /// <param name="size">The width of the block.</param>
    /// <returns>The shift.</returns>
    private static int AverageShift(int size)
    {
        if (size == H264FullTables.BlockSize)
        {
            return Twice;
        }

        return size == H264FullTables.BigBlockSize ? Thrice : Fourfold;
    }

    /// <summary>Adds up the first samples of an array.</summary>
    /// <param name="values">The samples.</param>
    /// <param name="count">How many to add.</param>
    /// <returns>The sum.</returns>
    private static int Sum(ReadOnlySpan<int> values, int count)
    {
        var sum = 0;
        for (var index = 0; index < count; index++)
        {
            sum += values[index];
        }

        return sum;
    }

    /// <summary>Fills in the samples a block has not got: missing top right samples copy the last top sample, and 8x8 blocks get filtered samples.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="size">The width of the block.</param>
    /// <param name="bitDepth">The bit depth of the samples.</param>
    private static void PrepareEdge(H264FullEdge edge, int size, int bitDepth)
    {
        var fallback = 1 << (bitDepth - 1);
        if (!edge.HasTop)
        {
            Array.Fill(edge.Top, fallback, 0, size * Twice);
        }
        else if (!edge.HasTopRight)
        {
            Array.Fill(edge.Top, edge.Top[size - 1], size, size);
        }

        if (!edge.HasLeft)
        {
            Array.Fill(edge.Left, fallback, 0, size);
        }

        if (!edge.HasCorner)
        {
            edge.Corner = fallback;
        }

        if (size == H264FullTables.BigBlockSize)
        {
            FilterEdge(edge);
        }
    }

    /// <summary>Smooths the neighbouring samples of an 8x8 block (clause 8.3.2.2.1).</summary>
    /// <param name="edge">The neighbouring samples.</param>
    private static void FilterEdge(H264FullEdge edge)
    {
        const int size = H264FullTables.BigBlockSize;
        var corner = edge.Corner;
        if (edge.HasTop)
        {
            SmoothRun(edge.Top, edge.TopSmoothed, size * Twice, corner, edge.HasCorner);
        }

        if (edge.HasLeft)
        {
            SmoothRun(edge.Left, edge.LeftSmoothed, size, corner, edge.HasCorner);
        }

        edge.Corner = FilteredCorner(edge, corner);
        if (edge.HasTop)
        {
            Array.Copy(edge.TopSmoothed, edge.Top, size * Twice);
        }

        if (edge.HasLeft)
        {
            Array.Copy(edge.LeftSmoothed, edge.Left, size);
        }
    }

    /// <summary>Smooths a run of neighbouring samples, with the corner as the sample before the first one when it is available.</summary>
    /// <param name="source">The samples.</param>
    /// <param name="target">Receives the smoothed samples.</param>
    /// <param name="length">The number of samples.</param>
    /// <param name="corner">The corner sample.</param>
    /// <param name="hasCorner">Whether the corner sample is available.</param>
    private static void SmoothRun(int[] source, int[] target, int length, int corner, bool hasCorner)
    {
        target[0] = hasCorner ? Smooth(corner, source[0], source[1]) : ((Thrice * source[0]) + source[1] + Twice) >> 2;
        for (var index = 1; index < length - 1; index++)
        {
            target[index] = Smooth(source[index - 1], source[index], source[index + 1]);
        }

        target[length - 1] = (source[length - Twice] + (Thrice * source[length - 1]) + Twice) >> 2;
    }

    /// <summary>Gets one sample of a directional prediction.</summary>
    /// <param name="edge">The prepared neighbouring samples.</param>
    /// <param name="mode">The prediction mode.</param>
    /// <param name="x">The column of the sample.</param>
    /// <param name="y">The row of the sample.</param>
    /// <param name="size">The width of the block.</param>
    /// <returns>The predicted value.</returns>
    private static int DirectionalValue(H264FullEdge edge, int mode, int x, int y, int size) => mode switch
    {
        Vertical => edge.Top[x],
        Horizontal => edge.Left[y],
        DiagonalDownLeft => DownLeftValue(edge, x, y, size),
        DiagonalDownRight => DownRight(edge, x, y),
        VerticalRight => VerticalRightValue(edge, x, y),
        HorizontalDown => HorizontalDownValue(edge, x, y),
        VerticalLeft => VerticalLeftValue(edge, x, y),
        _ => HorizontalUpValue(edge, x, y, size),
    };

    /// <summary>Gets one sample of the diagonal down left prediction.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="size">The width of the block.</param>
    /// <returns>The value.</returns>
    private static int DownLeftValue(H264FullEdge edge, int x, int y, int size)
    {
        var last = (size * Twice) - 1;
        return x == size - 1 && y == size - 1
            ? (edge.Top[last - 1] + (Thrice * edge.Top[last]) + Twice) >> 2
            : Smooth(edge.Top[x + y], edge.Top[x + y + 1], edge.Top[x + y + Twice]);
    }

    /// <summary>Smooths three samples: the middle counts double.</summary>
    /// <param name="first">The first sample.</param>
    /// <param name="second">The middle sample.</param>
    /// <param name="third">The third sample.</param>
    /// <returns>The smoothed value.</returns>
    private static int Smooth(int first, int second, int third) => (first + (Twice * second) + third + Twice) >> 2;

    /// <summary>Gets a sample along the top row, where position -1 is the corner.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="index">The position.</param>
    /// <returns>The sample.</returns>
    private static int TopAt(H264FullEdge edge, int index) => index < 0 ? edge.Corner : edge.Top[index];

    /// <summary>Gets a sample along the left column, where position -1 is the corner.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="index">The position.</param>
    /// <returns>The sample.</returns>
    private static int LeftAt(H264FullEdge edge, int index) => index < 0 ? edge.Corner : edge.Left[index];

    /// <summary>Gets one sample of the diagonal down right prediction.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The value.</returns>
    private static int DownRight(H264FullEdge edge, int x, int y)
    {
        if (x > y)
        {
            return Smooth(TopAt(edge, x - y - Twice), TopAt(edge, x - y - 1), TopAt(edge, x - y));
        }

        return x < y
            ? Smooth(LeftAt(edge, y - x - Twice), LeftAt(edge, y - x - 1), LeftAt(edge, y - x))
            : Smooth(edge.Top[0], edge.Corner, edge.Left[0]);
    }

    /// <summary>Gets one sample of the vertical right prediction.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The value.</returns>
    private static int VerticalRightValue(H264FullEdge edge, int x, int y)
    {
        var zone = (Twice * x) - y;
        var along = x - (y >> 1);
        if (zone >= 0)
        {
            return (zone & 1) == 0
                ? (TopAt(edge, along - 1) + TopAt(edge, along) + 1) >> 1
                : Smooth(TopAt(edge, along - Twice), TopAt(edge, along - 1), TopAt(edge, along));
        }

        var below = y - (Twice * x);
        return zone == -1
            ? Smooth(edge.Left[0], edge.Corner, edge.Top[0])
            : Smooth(LeftAt(edge, below - 1), LeftAt(edge, below - Twice), LeftAt(edge, below - Thrice));
    }

    /// <summary>Gets one sample of the horizontal down prediction.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The value.</returns>
    private static int HorizontalDownValue(H264FullEdge edge, int x, int y)
    {
        var zone = (Twice * y) - x;
        var along = y - (x >> 1);
        if (zone >= 0)
        {
            return (zone & 1) == 0
                ? (LeftAt(edge, along - 1) + LeftAt(edge, along) + 1) >> 1
                : Smooth(LeftAt(edge, along - Twice), LeftAt(edge, along - 1), LeftAt(edge, along));
        }

        var beside = x - (Twice * y);
        return zone == -1
            ? Smooth(edge.Left[0], edge.Corner, edge.Top[0])
            : Smooth(TopAt(edge, beside - 1), TopAt(edge, beside - Twice), TopAt(edge, beside - Thrice));
    }

    /// <summary>Gets one sample of the vertical left prediction.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The value.</returns>
    private static int VerticalLeftValue(H264FullEdge edge, int x, int y)
    {
        var along = x + (y >> 1);
        return (y & 1) == 0 ? (edge.Top[along] + edge.Top[along + 1] + 1) >> 1 : Smooth(edge.Top[along], edge.Top[along + 1], edge.Top[along + Twice]);
    }

    /// <summary>Gets one sample of the horizontal up prediction.</summary>
    /// <param name="edge">The neighbouring samples.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="size">The width of the block.</param>
    /// <returns>The value.</returns>
    private static int HorizontalUpValue(H264FullEdge edge, int x, int y, int size)
    {
        var zone = x + (Twice * y);
        var along = y + (x >> 1);
        var last = (Twice * size) - Thrice;
        if (zone > last)
        {
            return edge.Left[size - 1];
        }

        if (zone == last)
        {
            return (edge.Left[size - Twice] + (Thrice * edge.Left[size - 1]) + Twice) >> 2;
        }

        return (zone & 1) == 0 ? (edge.Left[along] + edge.Left[along + 1] + 1) >> 1 : Smooth(edge.Left[along], edge.Left[along + 1], edge.Left[along + Twice]);
    }
}
