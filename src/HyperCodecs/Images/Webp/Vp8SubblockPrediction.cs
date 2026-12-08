// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Predicts a VP8 luma subblock from its immediate and extended border.</summary>
internal static class Vp8SubblockPrediction
{
    /// <summary>The length of a subblock edge.</summary>
    private const int Edge = Vp8Coefficients.Edge;

    /// <summary>The corner sample index in the ordered border.</summary>
    private const int Corner = Edge;

    /// <summary>The index of the first sample across the top of the block.</summary>
    private const int TopStart = Corner + 1;

    /// <summary>The index of the last sample on the extended border.</summary>
    private const int Last = TopStart + (Edge * 2) - 1;

    /// <summary>The slope factor for half-step diagonal predictors.</summary>
    private const int DiagonalStep = 2;

    /// <summary>The diagonal beyond which upward prediction stays on the final left sample.</summary>
    private const int HorizontalLimit = (Edge - 1) * DiagonalStep;

    /// <summary>The divisor shift for averaging eight border samples.</summary>
    private const int NeighbourAverageShift = 3;

    /// <summary>The divisor shift for a weighted average of three samples.</summary>
    private const int WeightedShift = 2;

    /// <summary>The rounding bias for the weighted average.</summary>
    private const int WeightedRound = 2;

    /// <summary>Fills a single predicted luma subblock.</summary>
    /// <param name="pixels">The reconstructed luma plane.</param>
    /// <param name="block">The current subblock.</param>
    /// <param name="macroblockY">The first row of the encompassing macroblock.</param>
    /// <param name="mode">The prediction mode.</param>
    internal static void Predict(Span<byte> pixels, Vp8Block block, int macroblockY, Vp8BlockMode mode)
    {
        Span<byte> border = stackalloc byte[Last + 1];
        ReadBorder(pixels, block, macroblockY, border);
        var averageSample = mode == Vp8BlockMode.AveragePredictionMode ? AveragePrediction(border) : (byte)0;
        for (var y = 0; y < Edge; y++)
        {
            var output = pixels.Slice(((block.Y + y) * block.Stride) + block.X, Edge);
            for (var x = 0; x < Edge; x++)
            {
                output[x] = Pixel(border, mode, x, y, averageSample);
            }
        }
    }

    /// <summary>Reads the immediate left and top borders and the extended top-right samples.</summary>
    /// <param name="pixels">The reconstructed luma plane.</param>
    /// <param name="block">The current subblock.</param>
    /// <param name="macroblockY">The first row of the encompassing macroblock.</param>
    /// <param name="border">The ordered border from bottom left to top right.</param>
    private static void ReadBorder(ReadOnlySpan<byte> pixels, Vp8Block block, int macroblockY, Span<byte> border)
    {
        border[Corner] = Vp8IntraPrediction.Corner(pixels, block);
        for (var index = 0; index < Edge; index++)
        {
            border[Corner - 1 - index] = Vp8IntraPrediction.Left(pixels, block, index);
            border[TopStart + index] = Vp8IntraPrediction.Top(pixels, block, index);
        }

        var macroblockRight = (block.X + Edge) % Vp8Decode.MacroblockEdge == 0;
        var extra = block with { Y = macroblockRight ? macroblockY : block.Y };
        for (var index = 0; index < Edge; index++)
        {
            var x = Math.Min(Edge + index, block.Stride - 1 - block.X);
            border[TopStart + Edge + index] = Vp8IntraPrediction.Top(pixels, extra, x);
        }
    }

    /// <summary>Calculates the rounded average of the four left and four top pixels.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <returns>The average prediction.</returns>
    private static byte AveragePrediction(ReadOnlySpan<byte> border)
    {
        var sum = Edge;
        for (var index = 0; index < Edge; index++)
        {
            sum += border[index] + border[TopStart + index];
        }

        return (byte)(sum >> NeighbourAverageShift);
    }

    /// <summary>Predicts one sample, dispatching diagonal modes separately.</summary>
    /// <param name="border">The reconstructed border samples.</param>
    /// <param name="mode">The subblock prediction mode.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <param name="averageSample">The precomputed average sample for average mode.</param>
    /// <returns>The predicted sample.</returns>
    private static byte Pixel(ReadOnlySpan<byte> border, Vp8BlockMode mode, int x, int y, byte averageSample) =>
        mode switch
        {
            Vp8BlockMode.AveragePredictionMode => averageSample,
            Vp8BlockMode.TrueMotion => Vp8Inverse.Clip(border[Corner - 1 - y] + border[TopStart + x] - border[Corner]),
            Vp8BlockMode.Vertical => Weighted(border, TopStart + x),
            Vp8BlockMode.Horizontal => Weighted(border, Corner - 1 - y),
            _ => Diagonal(border, mode, x, y),
        };

    /// <summary>Predicts a directional sample within the subblock.</summary>
    /// <param name="border">The reconstructed border samples.</param>
    /// <param name="mode">The diagonal prediction mode.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <returns>The predicted sample.</returns>
    private static byte Diagonal(ReadOnlySpan<byte> border, Vp8BlockMode mode, int x, int y) =>
        mode switch
        {
            Vp8BlockMode.DownLeft => Weighted(border, TopStart + 1 + x + y),
            Vp8BlockMode.DownRight => Weighted(border, Corner + x - y),
            Vp8BlockMode.VerticalRight => VerticalRight(border, (DiagonalStep * x) - y),
            Vp8BlockMode.VerticalLeft => VerticalLeft(border, x, y),
            Vp8BlockMode.HorizontalDown => HorizontalDown(border, (DiagonalStep * y) - x),
            _ => HorizontalUp(border, (DiagonalStep * y) + x),
        };

    /// <summary>Predicts from a vertical-right diagonal.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <param name="diagonalPosition">The half-step coordinate.</param>
    /// <returns>The predicted sample.</returns>
    private static byte VerticalRight(ReadOnlySpan<byte> border, int diagonalPosition)
    {
        if (diagonalPosition < 0)
        {
            return Weighted(border, TopStart + diagonalPosition);
        }

        var center = Corner + (diagonalPosition >> 1);
        return (diagonalPosition & 1) == 0 ? Average(border, center) : Weighted(border, center + 1);
    }

    /// <summary>Predicts from a vertical-left diagonal.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <param name="x">The horizontal coordinate.</param>
    /// <param name="y">The vertical coordinate.</param>
    /// <returns>The predicted sample.</returns>
    private static byte VerticalLeft(ReadOnlySpan<byte> border, int x, int y)
    {
        var z = (DiagonalStep * x) + y;
        if (z >= Edge * DiagonalStep)
        {
            return Weighted(border, TopStart + Edge - 1 + y);
        }

        var center = TopStart + (z >> 1);
        return (z & 1) == 0 ? Average(border, center) : Weighted(border, center + 1);
    }

    /// <summary>Predicts from a horizontal-down diagonal.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <param name="diagonalPosition">The half-step coordinate.</param>
    /// <returns>The predicted sample.</returns>
    private static byte HorizontalDown(ReadOnlySpan<byte> border, int diagonalPosition)
    {
        const int nearLeft = Corner - 1;
        if (diagonalPosition < 0)
        {
            return Weighted(border, nearLeft - diagonalPosition);
        }

        var center = nearLeft - (diagonalPosition >> 1);
        return (diagonalPosition & 1) == 0 ? Average(border, center) : Weighted(border, center);
    }

    /// <summary>Predicts from a horizontal-up diagonal.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <param name="diagonalPosition">The half-step coordinate.</param>
    /// <returns>The predicted sample.</returns>
    private static byte HorizontalUp(ReadOnlySpan<byte> border, int diagonalPosition)
    {
        if (diagonalPosition >= HorizontalLimit)
        {
            return border[0];
        }

        var center = Corner - DiagonalStep - (diagonalPosition >> 1);
        return (diagonalPosition & 1) == 0 ? Average(border, center) : Weighted(border, center);
    }

    /// <summary>Returns the rounded average of two consecutive samples.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <param name="index">The index of the first sample.</param>
    /// <returns>The average.</returns>
    private static byte Average(ReadOnlySpan<byte> border, int index) => (byte)((border[index] + border[index + 1] + 1) >> 1);

    /// <summary>Smooths a border sample and repeats its neighbor at the endpoints.</summary>
    /// <param name="border">The neighboring samples.</param>
    /// <param name="index">The index of the center sample.</param>
    /// <returns>The weighted average.</returns>
    private static byte Weighted(ReadOnlySpan<byte> border, int index)
    {
        var center = border[index];
        var preceding = border[Math.Max(0, index - 1)];
        var following = border[Math.Min(Last, index + 1)];
        return (byte)((preceding + (DiagonalStep * center) + following + WeightedRound) >> WeightedShift);
    }
}
