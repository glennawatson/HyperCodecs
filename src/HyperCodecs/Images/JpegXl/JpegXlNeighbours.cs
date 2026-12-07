// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The reconstructed neighbours of a JPEG XL Modular sample.</summary>
/// <param name="Left">The preceding sample on the row.</param>
/// <param name="Top">The sample in the previous row.</param>
/// <param name="TopLeft">The top-left sample.</param>
/// <param name="TopRight">The top-right sample.</param>
/// <param name="LeftLeft">The second preceding sample on the row.</param>
/// <param name="TopTop">The sample two rows above.</param>
/// <param name="FarTopRight">The second sample to the right on the previous row.</param>
internal readonly record struct JpegXlNeighbours(int Left, int Top, int TopLeft, int TopRight, int LeftLeft, int TopTop, int FarTopRight)
{
    /// <summary>Gets the current unbounded gradient.</summary>
    internal int Gradient => Left + Top - TopLeft;

    /// <summary>Reads neighbours using the edge rules of ISO/IEC 18181-1:2024 Annex H.</summary>
    /// <param name="plane">The channel samples.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <param name="width">The channel width.</param>
    /// <returns>The available neighbours with edge fallback.</returns>
    internal static JpegXlNeighbours Read(ReadOnlySpan<int> plane, int x, int y, int width)
    {
        const int Far = 2;
        var index = (y * width) + x;
        var topAtEdge = y != 0 ? plane[index - width] : 0;
        var left = x != 0 ? plane[index - 1] : topAtEdge;
        var top = y != 0 ? topAtEdge : left;
        var topLeft = x != 0 && y != 0 ? plane[index - width - 1] : left;
        var topRight = GetUpperRight(plane, x, y, width, 1, top);
        var leftLeft = x > 1 ? plane[index - Far] : left;
        var topTop = y > 1 ? plane[index - (width * Far)] : top;
        var farTopRight = GetUpperRight(plane, x, y, width, Far, topRight);
        return new(left, top, topLeft, topRight, leftLeft, topTop, farTopRight);
    }

    /// <summary>Applies the selected Modular prediction function.</summary>
    /// <param name="predictor">The predictor identifier.</param>
    /// <param name="weighted">The current weighted prediction.</param>
    /// <returns>The predicted sample.</returns>
    internal int Predict(JpegXlPredictor predictor, int weighted) => predictor switch
    {
        JpegXlPredictor.Left => Left,
        JpegXlPredictor.Top => Top,
        JpegXlPredictor.Select => Math.Abs(Top - TopLeft) < Math.Abs(Left - TopLeft) ? Left : Top,
        JpegXlPredictor.Weighted => weighted,
        JpegXlPredictor.Gradient => Math.Clamp(Gradient, Math.Min(Left, Top), Math.Max(Left, Top)),
        JpegXlPredictor.TopLeft => TopLeft,
        JpegXlPredictor.TopRight => TopRight,
        JpegXlPredictor.LeftLeft => LeftLeft,
        _ => PredictAverage(predictor),
    };

    /// <summary>Finds a sample to the right in the row above.</summary>
    /// <param name="plane">The channel samples.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <param name="width">The channel width.</param>
    /// <param name="distance">The horizontal neighbour offset.</param>
    /// <param name="fallback">The nearest available sample at an edge.</param>
    /// <returns>The upper-right neighbour or fallback.</returns>
    private static int GetUpperRight(ReadOnlySpan<int> plane, int x, int y, int width, int distance, int fallback) =>
        x + distance < width && y != 0 ? plane[((y - 1) * width) + x + distance] : fallback;

    /// <summary>Applies one of the average predictors or predicts zero.</summary>
    /// <param name="predictor">The predictor identifier.</param>
    /// <returns>The predicted sample.</returns>
    private int PredictAverage(JpegXlPredictor predictor)
    {
        const int Pair = 2;
        return predictor switch
        {
            JpegXlPredictor.AverageLeftTop => (Left + Top) / Pair,
            JpegXlPredictor.AverageLeftDiagonal => (Left + TopLeft) / Pair,
            JpegXlPredictor.AverageDiagonalTop => (TopLeft + Top) / Pair,
            JpegXlPredictor.AverageTopRight => (Top + TopRight) / Pair,
            JpegXlPredictor.AverageSurround => AverageSurround(),
            _ => 0,
        };
    }

    /// <summary>Applies the surrounding-neighbour filter.</summary>
    /// <returns>The filtered sample.</returns>
    private int AverageSurround()
    {
        const int TopWeight = 6;
        const int TopTopWeight = 2;
        const int LeftWeight = 7;
        const int TopRightWeight = 3;
        const int Rounding = 8;
        const int Scale = 16;
        return ((TopWeight * Top) - (TopTopWeight * TopTop) + (LeftWeight * Left)
            + LeftLeft + FarTopRight + (TopRightWeight * TopRight) + Rounding) / Scale;
    }
}
