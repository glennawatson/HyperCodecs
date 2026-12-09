// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar residual paths of the wide FFV1 encoder agree.</summary>
public sealed class Ffv1WideEncoderTests
{
    /// <summary>The seed for the generated rows.</summary>
    private const int Seed = 6_464;

    /// <summary>A row length that is not a whole number of vectors.</summary>
    private const int RowLength = 37;

    /// <summary>The bias that flips the sign bit of a sixteen-bit sample.</summary>
    private const ushort SignedBias = 0x8000;

    /// <summary>Checks that the vector residuals match the scalar residuals.</summary>
    /// <param name="bias">The predictor bias.</param>
    /// <returns>The comparison.</returns>
    [Test]
    [Arguments((ushort)0)]
    [Arguments(SignedBias)]
    public async Task ComputeResiduals_VectorAndScalar_ProduceTheSameResiduals(ushort bias)
    {
        var current = new ushort[RowLength];
        var above = new ushort[RowLength];
        var random = new SeededRandom(Seed + bias);
        FillWords(random, current);
        FillWords(random, above);
        var vector = new ushort[RowLength];
        var scalar = new ushort[RowLength];
        Ffv1WideEncoder.ComputeResiduals(current, above, vector, bias, vectorize: true);
        Ffv1WideEncoder.ComputeResiduals(current, above, scalar, bias, vectorize: false);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Fills words from the generator.</summary>
    /// <param name="random">The generator.</param>
    /// <param name="words">The words to fill.</param>
    private static void FillWords(SeededRandom random, Span<ushort> words)
    {
        Span<byte> bytes = stackalloc byte[sizeof(ushort)];
        for (var index = 0; index < words.Length; index++)
        {
            random.NextBytes(bytes);
            words[index] = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        }
    }
}
