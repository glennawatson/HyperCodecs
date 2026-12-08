// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks quantised discrete cosine transform coefficients against the direct transform in T.81 A.3.3.</summary>
public sealed class JpegForwardDiscreteCosineTransformTests
{
    /// <summary>The number of generated blocks for checking coefficient precision.</summary>
    private const int Cases = 96;

    /// <summary>The level shift for eight-bit samples.</summary>
    private const int Center = 128;

    /// <summary>The denominator scale for the average normalization.</summary>
    private const double AverageScale = 2D;

    /// <summary>The tolerance at a rounding boundary for single precision arithmetic.</summary>
    private const double RoundingLimit = 0.5002;

    /// <summary>The largest number of input bytes used in each generated case.</summary>
    private const int InputLength = JpegDiscreteCosineTransformOrder.Coefficients + JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The deterministic seed for input samples and quantisation steps.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Checks natural coefficient order, quantisation and rounding for random sample blocks.</summary>
    [Test]
    public void Transform_GeneratedBlocks_AgreesWithDirectDiscreteCosineTransform() =>
        Gen.Byte.Array[InputLength].Sample(static input => MatchesReference(input), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Transforms a sample block with a different quantisation step for each coefficient.</summary>
    /// <param name="data">Input samples followed by quantisation steps minus one.</param>
    /// <returns>Whether the result rounds each reference coefficient within single-precision tolerance.</returns>
    private static bool MatchesReference(ReadOnlySpan<byte> data)
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        Span<float> samples = stackalloc float[Block];
        Span<float> factors = stackalloc float[Block];
        Span<int> actual = stackalloc int[Block];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = data[index] - Center;
            factors[index] = 1F / (data[Block + index] + 1);
        }

        JpegForwardDiscreteCosineTransform.Transform(samples, factors, actual);
        if (!MatchesCoefficients(samples, data[Block..], actual))
        {
            return false;
        }

        factors.Fill(1F);
        Span<byte> unitSteps = stackalloc byte[Block];
        unitSteps.Clear();
        JpegForwardDiscreteCosineTransform.Transform(samples, factors, actual);
        return MatchesCoefficients(samples, unitSteps, actual);
    }

    /// <summary>Checks every quantised coefficient against its own direct discrete cosine transform sum.</summary>
    /// <param name="samples">The level-shifted input block.</param>
    /// <param name="steps">The quantisation steps minus one.</param>
    /// <param name="actual">The predicted quantised coefficient block.</param>
    /// <returns>Whether every coefficient is within its quantisation interval.</returns>
    private static bool MatchesCoefficients(ReadOnlySpan<float> samples, ReadOnlySpan<byte> steps, ReadOnlySpan<int> actual)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        for (var verticalFrequency = 0; verticalFrequency < Side; verticalFrequency++)
        {
            for (var horizontalFrequency = 0; horizontalFrequency < Side; horizontalFrequency++)
            {
                var index = (verticalFrequency * Side) + horizontalFrequency;
                var scaled = DirectCoefficient(samples, horizontalFrequency, verticalFrequency) / (steps[index] + 1);
                if (Math.Abs(actual[index] - scaled) > RoundingLimit)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Evaluates the two-dimensional cosine sum in double precision.</summary>
    /// <param name="samples">The level-shifted input block.</param>
    /// <param name="horizontalFrequency">The horizontal frequency.</param>
    /// <param name="verticalFrequency">The vertical frequency.</param>
    /// <returns>The unquantised coefficient.</returns>
    private static double DirectCoefficient(ReadOnlySpan<float> samples, int horizontalFrequency, int verticalFrequency)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        var sum = 0D;
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                sum += samples[(y * Side) + x] * Weight(x, horizontalFrequency) * Weight(y, verticalFrequency);
            }
        }

        return sum;
    }

    /// <summary>Gets the normalized weight for one axis of the transform.</summary>
    /// <param name="sample">The sample position along the axis.</param>
    /// <param name="frequency">The coefficient position along the axis.</param>
    /// <returns>The scaled cosine weight.</returns>
    private static double Weight(int sample, int frequency)
    {
        const double Half = 0.5;
        const int Period = JpegDiscreteCosineTransformOrder.Side + JpegDiscreteCosineTransformOrder.Side;
        return frequency == 0
            ? Half / Math.Sqrt(AverageScale)
            : Half * Math.Cos((sample + sample + 1) * frequency * Math.PI / Period);
    }
}
