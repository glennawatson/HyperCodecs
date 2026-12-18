// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>
/// The single precision AAN inverse transform that FFmpeg selects with <c>-idct faani</c>, which makes MPEG-4 pictures reproducible
/// bit for bit. The shared video transform rounds half-way values upwards, while this one rounds them to the nearest even
/// value and orders its arithmetic like the reference, so a flat block with a half-way value comes out the same.
/// </summary>
internal static class Mpeg4InverseTransform
{
    /// <summary>The position of the third frequency in a line of eight.</summary>
    private const int Frequency2 = 2;

    /// <summary>The position of the fourth frequency in a line of eight.</summary>
    private const int Frequency3 = 3;

    /// <summary>The position of the fifth frequency in a line of eight.</summary>
    private const int Frequency4 = 4;

    /// <summary>The position of the sixth frequency in a line of eight.</summary>
    private const int Frequency5 = 5;

    /// <summary>The position of the seventh frequency in a line of eight.</summary>
    private const int Frequency6 = 6;

    /// <summary>The position of the eighth frequency in a line of eight.</summary>
    private const int Frequency7 = 7;

    /// <summary>The cosine of π/16 times the square root of two.</summary>
    private const double Scale1 = 1.3870398453221474618216;

    /// <summary>The cosine of 2π/16 times the square root of two.</summary>
    private const double Scale2 = 1.3065629648763765278566;

    /// <summary>The cosine of 3π/16 times the square root of two.</summary>
    private const double Scale3 = 1.1758756024193587169745;

    /// <summary>The cosine of 5π/16 times the square root of two.</summary>
    private const double Scale5 = 0.7856949583871021812779;

    /// <summary>The cosine of 6π/16 times the square root of two.</summary>
    private const double Scale6 = 0.5411961001461969843997;

    /// <summary>The cosine of 7π/16 times the square root of two.</summary>
    private const double Scale7 = 0.2758993792829430123360;

    /// <summary>The cosine of 4π/16.</summary>
    private const double CosineFour = 0.70710678118654752438;

    /// <summary>The cosine of 2π/16.</summary>
    private const double CosineTwo = 0.92387953251128675613;

    /// <summary>The factor of the difference of the second and sixth frequencies and of the sum of the first pair.</summary>
    private const double TwiceCosineFour = 2 * CosineFour;

    /// <summary>The factor that combines the differences of the odd frequencies, first form.</summary>
    private const double OddFirst = 2 * (Scale6 - CosineTwo);

    /// <summary>The factor that combines the differences of the odd frequencies, second form.</summary>
    private const double OddSecond = 2 * CosineTwo;

    /// <summary>The factor that combines the differences of the odd frequencies, third form.</summary>
    private const double OddThird = 2 * (CosineTwo - Scale2);

    /// <summary>The divisor of a one dimensional transform pair.</summary>
    private const double PairDivisor = 8;

    /// <summary>The factors that scale each coefficient before the transform.</summary>
    private static readonly float[] Prescale = BuildPrescale();

    /// <summary>Writes an intra block, whose constant coefficient already carries the sample midpoint.</summary>
    /// <param name="coefficients">The 64 dequantised coefficients in raster order.</param>
    /// <param name="destination">The plane starting at the block's first sample.</param>
    /// <param name="stride">The distance between rows of the block.</param>
    internal static void Put(ReadOnlySpan<int> coefficients, Span<byte> destination, int stride)
    {
        if (!coefficients[1..].ContainsAnyExcept(0))
        {
            FillConstant(coefficients[0], destination, stride);
            return;
        }

        Span<float> values = stackalloc float[Mpeg4Constants.BlockLength];
        Transform(coefficients, values);
        for (var row = 0; row < Mpeg4Constants.BlockSide; row++)
        {
            var line = destination.Slice(row * stride, Mpeg4Constants.BlockSide);
            for (var column = 0; column < Mpeg4Constants.BlockSide; column++)
            {
                line[column] = Clip(Round(values[(row * Mpeg4Constants.BlockSide) + column]));
            }
        }
    }

    /// <summary>Adds the residual of an inter block to its prediction.</summary>
    /// <param name="coefficients">The 64 dequantised coefficients in raster order.</param>
    /// <param name="destination">The predicted plane starting at the block's first sample.</param>
    /// <param name="stride">The distance between rows of the block.</param>
    internal static void Add(ReadOnlySpan<int> coefficients, Span<byte> destination, int stride)
    {
        Span<float> values = stackalloc float[Mpeg4Constants.BlockLength];
        Transform(coefficients, values);
        for (var row = 0; row < Mpeg4Constants.BlockSide; row++)
        {
            var line = destination.Slice(row * stride, Mpeg4Constants.BlockSide);
            for (var column = 0; column < Mpeg4Constants.BlockSide; column++)
            {
                line[column] = Clip(line[column] + Round(values[(row * Mpeg4Constants.BlockSide) + column]));
            }
        }
    }

    /// <summary>Builds the prescale table: the product of the scales of a coefficient's row and column, over eight.</summary>
    /// <returns>The 64 factors.</returns>
    private static float[] BuildPrescale()
    {
        ReadOnlySpan<double> scales = [1, Scale1, Scale2, Scale3, 1, Scale5, Scale6, Scale7];
        var table = new float[Mpeg4Constants.BlockLength];
        for (var row = 0; row < Mpeg4Constants.BlockSide; row++)
        {
            for (var column = 0; column < Mpeg4Constants.BlockSide; column++)
            {
                table[(row * Mpeg4Constants.BlockSide) + column] = (float)(scales[row] * scales[column] / PairDivisor);
            }
        }

        return table;
    }

    /// <summary>Rounds to the nearest integer, taking half-way values to the even neighbour.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The integer.</returns>
    private static int Round(float value) => (int)MathF.Round(value);

    /// <summary>Limits a value to the sample range.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The sample.</returns>
    private static byte Clip(int value) => (byte)Math.Clamp(value, byte.MinValue, byte.MaxValue);

    /// <summary>Writes a block whose only coefficient is the constant one, which every sample then equals.</summary>
    /// <param name="constant">The constant coefficient.</param>
    /// <param name="destination">The plane starting at the block's first sample.</param>
    /// <param name="stride">The distance between rows of the block.</param>
    private static void FillConstant(int constant, Span<byte> destination, int stride)
    {
        var sample = Clip(Round(constant * Prescale[0]));
        for (var row = 0; row < Mpeg4Constants.BlockSide; row++)
        {
            destination.Slice(row * stride, Mpeg4Constants.BlockSide).Fill(sample);
        }
    }

    /// <summary>Runs the row pass then the column pass.</summary>
    /// <param name="coefficients">The coefficients in raster order.</param>
    /// <param name="values">Receives the 64 transformed values in raster order.</param>
    private static void Transform(ReadOnlySpan<int> coefficients, Span<float> values)
    {
        for (var index = 0; index < Mpeg4Constants.BlockLength; index++)
        {
            values[index] = coefficients[index] * Prescale[index];
        }

        for (var row = 0; row < Mpeg4Constants.BlockSide; row++)
        {
            Line(values, row * Mpeg4Constants.BlockSide, 1);
        }

        for (var column = 0; column < Mpeg4Constants.BlockSide; column++)
        {
            Line(values, column, Mpeg4Constants.BlockSide);
        }
    }

    /// <summary>Transforms eight values in place, spaced a step apart.</summary>
    /// <param name="values">The values.</param>
    /// <param name="start">The index of the first value.</param>
    /// <param name="step">The distance between values.</param>
    private static void Line(Span<float> values, int start, int step)
    {
        var sumOne = values[start + step] + values[start + (Frequency7 * step)];
        var differenceOne = values[start + step] - values[start + (Frequency7 * step)];
        var sumFive = values[start + (Frequency5 * step)] + values[start + (Frequency3 * step)];
        var differenceFive = values[start + (Frequency5 * step)] - values[start + (Frequency3 * step)];

        var oddZero = sumOne + sumFive;
        var oddTwo = (float)((sumOne - sumFive) * TwiceCosineFour);
        var oddThree = (float)((differenceOne * OddFirst) - (differenceFive * OddSecond));
        var oddOne = (float)((differenceFive * OddThird) + (differenceOne * OddSecond));

        oddOne -= oddZero;
        oddTwo -= oddOne;
        oddThree += oddTwo;

        var sumTwo = values[start + (Frequency2 * step)] + values[start + (Frequency6 * step)];
        var differenceTwo = values[start + (Frequency2 * step)] - values[start + (Frequency6 * step)];
        differenceTwo = (float)(differenceTwo * TwiceCosineFour);
        differenceTwo -= sumTwo;

        var sumZero = values[start] + values[start + (Frequency4 * step)];
        var differenceZero = values[start] - values[start + (Frequency4 * step)];

        var evenZero = sumZero + sumTwo;
        var evenThree = sumZero - sumTwo;
        var evenOne = differenceZero + differenceTwo;
        var evenTwo = differenceZero - differenceTwo;

        values[start] = evenZero + oddZero;
        values[start + (Frequency7 * step)] = evenZero - oddZero;
        values[start + step] = evenOne + oddOne;
        values[start + (Frequency6 * step)] = evenOne - oddOne;
        values[start + (Frequency2 * step)] = evenTwo + oddTwo;
        values[start + (Frequency5 * step)] = evenTwo - oddTwo;
        values[start + (Frequency3 * step)] = evenThree - oddThree;
        values[start + (Frequency4 * step)] = evenThree + oddThree;
    }
}
