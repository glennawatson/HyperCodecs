// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests that the inverse transform gives the same samples one lane at a time as it does four lanes at a time.</summary>
public sealed class JpegInverseDiscreteCosineTransformScalarTests
{
    /// <summary>The seed that makes the generated blocks repeatable.</summary>
    private const string Seed = "0Kq2VZrR0Nw5";

    /// <summary>The blocks tried.</summary>
    private const int Blocks = 20_000;

    /// <summary>The coefficients in a block.</summary>
    private const int Coefficients = 64;

    /// <summary>The largest coefficient magnitude tried, which is more than a coded block holds.</summary>
    private const int Largest = 2_048;

    /// <summary>The largest quantisation step tried.</summary>
    private const int LargestStep = 64;

    /// <summary>The precision of a sample of 8 bits.</summary>
    private const int EightBits = 8;

    /// <summary>The precision of a sample of 12 bits.</summary>
    private const int TwelveBits = 12;

    /// <summary>The stride of the output rows, which is wider than a block.</summary>
    private const int Stride = 11;

    /// <summary>The rows of the output.</summary>
    private const int Rows = 8;

    /// <summary>Checks that random blocks give the same samples through both routes, for the byte and the twelve bit precision.</summary>
    /// <param name="precision">The precision of a sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EightBits)]
    [Arguments(TwelveBits)]
    public async Task Write_RandomBlocks_ScalarMatchesVectors(int precision)
    {
        if (!Vector128.IsHardwareAccelerated)
        {
            await Assert.That(Vector128.IsHardwareAccelerated).IsFalse();
            return;
        }

        var midpoint = 1 << (precision - 1);
        var maximum = (1 << precision) - 1;
        var steps = Gen.Int[1, LargestStep].Select(static step => (ushort)step).Array[Coefficients];
        var block = Gen.Int[-Largest, Largest].Array[Coefficients];
        Gen.Select(block, steps, static (coefficients, quantisation) => new QuantisedBlock(coefficients, quantisation)).Sample(
            pair =>
            {
                var scalar = new byte[Rows * Stride];
                var vector = new byte[Rows * Stride];
                JpegInverseDiscreteCosineTransformScalar.Write(pair.Coefficients, pair.Steps, scalar, Stride, midpoint, maximum);
                JpegInverseDiscreteCosineTransformVectors.Write(pair.Coefficients, pair.Steps, vector, Stride, midpoint, maximum);
                return scalar.AsSpan().SequenceEqual(vector);
            },
            seed: Seed,
            iter: Blocks,
            threads: 1);
        await Assert.That(maximum).IsGreaterThan(midpoint);
    }
}
