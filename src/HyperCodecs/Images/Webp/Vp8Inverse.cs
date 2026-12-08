// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>Inverts VP8's separable four-point Walsh and cosine transforms.</summary>
internal static class Vp8Inverse
{
    /// <summary>The number of components in a one-dimensional transform.</summary>
    private const int Edge = Vp8Coefficients.Edge;

    /// <summary>The ordinal of the third element of a four-point vector.</summary>
    private const int Third = 2;

    /// <summary>The ordinal of the fourth element of a four-point vector.</summary>
    private const int Fourth = 3;

    /// <summary>The fractional precision of the VP8 trigonometric factors.</summary>
    private const int CoefficientBits = 16;

    /// <summary>The fixed-point value of sqrt(2) sin(pi / 8).</summary>
    private const int Sine = 35_468;

    /// <summary>The fixed-point value of sqrt(2) cos(pi / 8) minus one.</summary>
    private const int CosineMinusOne = 20_091;

    /// <summary>The common scale reduction after each two-dimensional inverse.</summary>
    private const int NormalizationBits = 3;

    /// <summary>The rounding bias for the inverse discrete cosine transform.</summary>
    private const int DiscreteCosineTransformRound = 4;

    /// <summary>The rounding bias for the inverse Walsh transform.</summary>
    private const int WalshRound = 3;

    /// <summary>Recovers the sixteen luma average values from the Walsh coefficients.</summary>
    /// <param name="coefficients">The Walsh coefficients, then the recovered average values.</param>
    /// <param name="end">The last nonzero scan position plus one.</param>
    internal static void Walsh(Span<short> coefficients, int end)
    {
        if (end <= 1)
        {
            coefficients.Fill((short)((coefficients[0] + WalshRound) >> NormalizationBits));
            return;
        }

        for (var column = 0; column < Edge; column++)
        {
            WalshLine(coefficients[column..], Edge, 0, 0);
        }

        for (var row = 0; row < coefficients.Length; row += Edge)
        {
            WalshLine(coefficients[row..], 1, WalshRound, NormalizationBits);
        }
    }

    /// <summary>Adds the spatial residue to the predicted block.</summary>
    /// <param name="coefficients">The inverse discrete cosine transform input, disposable scratch.</param>
    /// <param name="end">The last nonzero scan position plus one, excluding a shared average coefficient.</param>
    /// <param name="pixels">The output plane.</param>
    /// <param name="block">The predicted block's location.</param>
    internal static void AddDiscreteCosineTransform(Span<short> coefficients, int end, Span<byte> pixels, Vp8Block block)
    {
        if (end <= 1)
        {
            var constantResidual = (coefficients[0] + DiscreteCosineTransformRound) >> NormalizationBits;
            if (constantResidual != 0)
            {
                AddAverage(constantResidual, pixels, block);
            }

            return;
        }

        for (var column = 0; column < Edge; column++)
        {
            DiscreteCosineTransformLine(coefficients[column..], Edge, 0, 0);
        }

        for (var row = 0; row < Edge; row++)
        {
            var residue = coefficients.Slice(row * Edge, Edge);
            DiscreteCosineTransformLine(residue, 1, DiscreteCosineTransformRound, NormalizationBits);
            var output = pixels.Slice(((block.Y + row) * block.Stride) + block.X, Edge);
            for (var column = 0; column < Edge; column++)
            {
                output[column] = Clip(output[column] + residue[column]);
            }
        }
    }

    /// <summary>Clamps an integer to the valid reconstructed sample range.</summary>
    /// <param name="sample">The sample after reconstruction.</param>
    /// <returns>The bounded sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Clip(int sample) => (byte)Math.Clamp(sample, 0, byte.MaxValue);

    /// <summary>Applies one inverse Walsh pass to four samples.</summary>
    /// <param name="line">The coefficients starting at the first sample.</param>
    /// <param name="step">The sample spacing.</param>
    /// <param name="bias">The rounding bias for the final pass.</param>
    /// <param name="shift">The scale reduction for the final pass.</param>
    private static void WalshLine(Span<short> line, int step, int bias, int shift)
    {
        var twice = Third * step;
        var thrice = Fourth * step;
        var sumOuter = line[0] + line[thrice];
        var sumInner = line[step] + line[twice];
        var differenceOuter = line[0] - line[thrice];
        var differenceInner = line[step] - line[twice];
        line[0] = (short)((sumOuter + sumInner + bias) >> shift);
        line[step] = (short)((differenceOuter + differenceInner + bias) >> shift);
        line[twice] = (short)((sumOuter - sumInner + bias) >> shift);
        line[thrice] = (short)((differenceOuter - differenceInner + bias) >> shift);
    }

    /// <summary>Applies one inverse discrete cosine transform pass to four samples.</summary>
    /// <param name="line">The coefficients starting at the first sample.</param>
    /// <param name="step">The sample spacing.</param>
    /// <param name="bias">The rounding bias for the final pass.</param>
    /// <param name="shift">The scale reduction for the final pass.</param>
    private static void DiscreteCosineTransformLine(Span<short> line, int step, int bias, int shift)
    {
        var twice = Third * step;
        var thrice = Fourth * step;
        var evenSum = line[0] + line[twice];
        var evenDifference = line[0] - line[twice];
        var firstOdd = line[step];
        var secondOdd = line[thrice];
        var oddDifference = Scale(firstOdd, Sine) - (secondOdd + Scale(secondOdd, CosineMinusOne));
        var oddSum = firstOdd + Scale(firstOdd, CosineMinusOne) + Scale(secondOdd, Sine);
        line[0] = (short)((evenSum + oddSum + bias) >> shift);
        line[step] = (short)((evenDifference + oddDifference + bias) >> shift);
        line[twice] = (short)((evenDifference - oddDifference + bias) >> shift);
        line[thrice] = (short)((evenSum - oddSum + bias) >> shift);
    }

    /// <summary>Applies a fixed-point transform scale.</summary>
    /// <param name="value">The coefficient value.</param>
    /// <param name="scale">The fixed-point factor.</param>
    /// <returns>The scaled value.</returns>
    private static int Scale(int value, int scale) => (value * scale) >> CoefficientBits;

    /// <summary>Adds a common discrete cosine transform average residue to the whole predicted block.</summary>
    /// <param name="constantResidual">The spatial average residue.</param>
    /// <param name="pixels">The output plane.</param>
    /// <param name="block">The predicted block's location.</param>
    private static void AddAverage(int constantResidual, Span<byte> pixels, Vp8Block block)
    {
        for (var y = 0; y < Edge; y++)
        {
            var row = pixels.Slice(((block.Y + y) * block.Stride) + block.X, Edge);
            for (var x = 0; x < Edge; x++)
            {
                row[x] = Clip(row[x] + constantResidual);
            }
        }
    }
}
