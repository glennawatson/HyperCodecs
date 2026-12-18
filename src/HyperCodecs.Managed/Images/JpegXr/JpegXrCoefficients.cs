// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>One average transform coefficient or quantizer for each image component.</summary>
/// <param name="Y">The luma value.</param>
/// <param name="U">The first chroma value; zero for grayscale coefficients.</param>
/// <param name="V">The second chroma value; zero for grayscale coefficients.</param>
internal readonly record struct JpegXrCoefficients(int Y, int U, int V)
{
    /// <summary>The relative weight of luma when comparing gradients.</summary>
    private const int LumaWeight = 2;

    /// <summary>The required gradient ratio to prefer one predictor over the average.</summary>
    private const int DirectionThreshold = 4;

    /// <summary>Selects the quantized average predictor from the available neighboring macroblocks.</summary>
    /// <param name="left">The preceding macroblock in the same row.</param>
    /// <param name="top">The macroblock directly above the current one.</param>
    /// <param name="corner">The macroblock above and to the left of the current one.</param>
    /// <param name="column">The column within the tile, in macroblocks.</param>
    /// <param name="row">The row within the tile, in macroblocks.</param>
    /// <returns>The predicted coefficients for the current macroblock.</returns>
    internal static JpegXrCoefficients Predict(
        JpegXrCoefficients left,
        JpegXrCoefficients top,
        JpegXrCoefficients corner,
        int column,
        int row)
    {
        if (column == 0)
        {
            return top;
        }

        if (row == 0)
        {
            return left;
        }

        var horizontal = Difference(corner, left);
        var vertical = Difference(corner, top);
        if (horizontal * DirectionThreshold < vertical)
        {
            return top;
        }

        return vertical * DirectionThreshold < horizontal
            ? left
            : new(Average(left.Y, top.Y), Average(left.U, top.U), Average(left.V, top.V));
    }

    /// <summary>Adds the predictor without allowing an out-of-range coefficient to wrap.</summary>
    /// <param name="residual">The macroblock's coded coefficient difference.</param>
    /// <param name="predictor">The predicted coefficient for each component.</param>
    /// <returns>The reconstructed, quantized coefficients.</returns>
    internal static JpegXrCoefficients Add(JpegXrCoefficients residual, JpegXrCoefficients predictor) =>
        new(CheckRange((long)residual.Y + predictor.Y), CheckRange((long)residual.U + predictor.U), CheckRange((long)residual.V + predictor.V));

    /// <summary>Rejects coefficients outside the signed 32-bit range allowed by T.832.</summary>
    /// <param name="value">The exact result before narrowing.</param>
    /// <returns>The validated coefficient.</returns>
    /// <exception cref="InvalidDataException">The coefficient is outside the signed 32-bit range.</exception>
    internal static int CheckRange(long value) => value is >= int.MinValue and <= int.MaxValue
        ? (int)value
        : throw new InvalidDataException("A JPEG XR DC coefficient is outside its permitted range.");

    /// <summary>Computes the weighted gradient between two sets of adjacent coefficients.</summary>
    /// <param name="firstCoefficients">The coefficients of the first macroblock.</param>
    /// <param name="secondCoefficients">The coefficients of the second macroblock.</param>
    /// <returns>The weighted absolute difference across the components.</returns>
    private static long Difference(JpegXrCoefficients firstCoefficients, JpegXrCoefficients secondCoefficients) =>
        (Math.Abs((long)firstCoefficients.Y - secondCoefficients.Y) * LumaWeight)
        + Math.Abs((long)firstCoefficients.U - secondCoefficients.U)
        + Math.Abs((long)firstCoefficients.V - secondCoefficients.V);

    /// <summary>Averages two signed coefficients with downward rounding.</summary>
    /// <param name="firstCoefficient">The left coefficient.</param>
    /// <param name="secondCoefficient">The top coefficient.</param>
    /// <returns>The average without intermediate overflow.</returns>
    private static int Average(int firstCoefficient, int secondCoefficient) => (int)(((long)firstCoefficient + secondCoefficient) >> 1);
}
