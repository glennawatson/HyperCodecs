// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar row averages of the wide half resampler agree.</summary>
public sealed class WideHalfResamplerTests
{
    /// <summary>The output samples, which is not a whole number of vectors.</summary>
    private const int TargetWidth = 37;

    /// <summary>The source samples per output sample.</summary>
    private const int Factor = 2;

    /// <summary>The number of different sixteen-bit sample values.</summary>
    private const int SampleValues = ushort.MaxValue + 1;

    /// <summary>The shift that divides four samples and drops six bits.</summary>
    private const int Shift = 8;

    /// <summary>The seed for the generated rows.</summary>
    private const int Seed = 4_242;

    /// <summary>Checks that the vector average matches the scalar average.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AverageRow_VectorAndScalar_ProduceTheSameBytes()
    {
        var random = new SeededRandom(Seed);
        var top = new ushort[TargetWidth * Factor];
        var bottom = new ushort[TargetWidth * Factor];
        for (var index = 0; index < top.Length; index++)
        {
            top[index] = (ushort)random.Next(SampleValues);
            bottom[index] = (ushort)random.Next(SampleValues);
        }

        var vector = new byte[TargetWidth];
        var scalar = new byte[TargetWidth];
        WideHalfResampler.AverageRow(top, bottom, vector, Shift, vectorize: true);
        WideHalfResampler.AverageRow(top, bottom, scalar, Shift, vectorize: false);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }
}
