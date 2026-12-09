// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks SIMD and scalar inverse discrete cosine transform output against the direct T.81 A.3.3 equation.</summary>
public sealed class JpegInverseDiscreteCosineTransformTests
{
    /// <summary>Samples per block row.</summary>
    private const int Side = JpegDiscreteCosineTransformOrder.Side;

    /// <summary>Frequencies per block.</summary>
    private const int Count = JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>Baseline JPEG precision.</summary>
    private const int Baseline = 8;

    /// <summary>Extended JPEG precision.</summary>
    private const int Extended = 12;

    /// <summary>Stride with padding to detect stores outside each eight-pixel row.</summary>
    private const int Stride = 13;

    /// <summary>Marks bytes outside the output block.</summary>
    private const byte Guard = 0x6B;

    /// <summary>Double-precision cosine terms calculated from the specification's equation.</summary>
    private static readonly double[] ReferenceBasis = BuildBasis();

    /// <summary>Checks all one-coefficient blocks, including DC-only output and every vector lane.</summary>
    /// <param name="precision">The original JPEG sample precision.</param>
    /// <param name="cancellationToken">Cancels the test between blocks.</param>
    /// <returns>The direct-transform assertion.</returns>
    [Test]
    [Arguments(Baseline)]
    [Arguments(Extended)]
    public async Task Write_EveryFrequencyAndSignedImpulse_MatchesDirectEquation(int precision, CancellationToken cancellationToken)
    {
        const int Impulse = 53;
        const ushort Step = 7;
        Span<int> coefficients = stackalloc int[Count];
        Span<ushort> steps = stackalloc ushort[Count];
        coefficients.Clear();
        steps.Fill(Step);
        var consistent = true;
        for (var frequency = 0; frequency < Count; frequency++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            coefficients[frequency] = Impulse;
            consistent &= MatchesDirect(coefficients, steps, precision);
            coefficients[frequency] = -Impulse;
            consistent &= MatchesDirect(coefficients, steps, precision);
            coefficients[frequency] = 0;
        }

        await Assert.That(consistent).IsTrue();
    }

    /// <summary>Checks full-range dequantisation, rounding, clipping, and unchanged row padding.</summary>
    /// <param name="precision">The original JPEG sample precision.</param>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    [Arguments(Baseline)]
    [Arguments(Extended)]
    public void Write_GeneratedBlocks_MatchesDirectEquation(int precision, CancellationToken cancellationToken)
    {
        const int MaximumCoefficient = 511;
        const int MaximumStep = 63;
        const int Cases = 128;
        var coefficients = Gen.Int[-MaximumCoefficient, MaximumCoefficient].Array[Count];
        var steps = Gen.UShort[1, MaximumStep].Array[Count];
        Gen.Select(coefficients, steps, static (values, steps) => new Block(values, steps))
            .Sample(block => CheckBlock(block, precision, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Runs the direct equation for one generated block.</summary>
    /// <param name="block">The natural-order coefficients and their quantisation steps.</param>
    /// <param name="precision">The coded precision.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Whether conversion and row placement match.</returns>
    private static bool CheckBlock(Block block, int precision, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return MatchesDirect(block.Coefficients, block.Steps, precision);
    }

    /// <summary>Checks the rounded samples and the bytes that surround each row.</summary>
    /// <param name="coefficients">The quantised frequency values.</param>
    /// <param name="steps">The dequantisation multipliers.</param>
    /// <param name="precision">The coded precision.</param>
    /// <returns>Whether the direct result differs by at most one output code, without padding writes.</returns>
    private static bool MatchesDirect(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> steps, int precision)
    {
        Span<byte> output = stackalloc byte[(Stride * Side) + 1];
        output.Fill(Guard);
        JpegInverseDiscreteCosineTransform.Write(coefficients, steps, output[1..], Stride, precision);
        for (var y = 0; y < Side; y++)
        {
            var row = output.Slice(1 + (y * Stride), Stride);
            for (var x = 0; x < Side; x++)
            {
                var expected = Sample(coefficients, steps, x, y, precision);
                if (Math.Abs(expected - row[x]) > 1)
                {
                    return false;
                }
            }

            if (row[Side..].IndexOfAnyExcept(Guard) >= 0)
            {
                return false;
            }
        }

        return output[0] == Guard;
    }

    /// <summary>Evaluates T.81 A.3.3 directly, without a separable or factored transform.</summary>
    /// <param name="coefficients">The frequency values.</param>
    /// <param name="steps">The dequantisation steps.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <param name="precision">The coded precision.</param>
    /// <returns>The rounded and clipped RGBA8 channel code.</returns>
    private static int Sample(ReadOnlySpan<int> coefficients, ReadOnlySpan<ushort> steps, int x, int y, int precision)
    {
        const double Half = 0.5;
        var sum = 0.0;
        for (var verticalFrequency = 0; verticalFrequency < Side; verticalFrequency++)
        {
            var vertical = ReferenceBasis[(y * Side) + verticalFrequency];
            for (var horizontalFrequency = 0; horizontalFrequency < Side; horizontalFrequency++)
            {
                var index = (verticalFrequency * Side) + horizontalFrequency;
                sum += (double)coefficients[index] * steps[index] * vertical * ReferenceBasis[(x * Side) + horizontalFrequency];
            }
        }

        var maximum = (1 << precision) - 1;
        var shifted = (int)Math.Clamp(sum + (1 << (precision - 1)) + Half, 0, maximum);
        return ((shifted * byte.MaxValue) + (maximum >> 1)) / maximum;
    }

    /// <summary>Creates the cosine weights directly from their definition.</summary>
    /// <returns>The weights in position-by-frequency order.</returns>
    private static double[] BuildBasis()
    {
        const int Twice = 2;
        const double Half = 0.5;
        var basis = new double[Count];
        for (var x = 0; x < Side; x++)
        {
            basis[x * Side] = Half / Math.Sqrt(Twice);
            for (var frequency = 1; frequency < Side; frequency++)
            {
                basis[(x * Side) + frequency] = Half * Math.Cos(((Twice * x) + 1) * frequency * Math.PI / (Twice * Side));
            }
        }

        return basis;
    }

    /// <summary>A generated quantised frequency block.</summary>
    /// <param name="Coefficients">The signed frequency coefficients.</param>
    /// <param name="Steps">The positive quantisation steps.</param>
    private sealed record Block(int[] Coefficients, ushort[] Steps);
}
