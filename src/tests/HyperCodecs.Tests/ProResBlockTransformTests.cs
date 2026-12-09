// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.ProRes;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar block loads of the ProRes forward transform agree.</summary>
public sealed class ProResBlockTransformTests
{
    /// <summary>The plane width, which leaves a partial block at the right edge.</summary>
    private const int Width = 20;

    /// <summary>The plane height.</summary>
    private const int Height = 8;

    /// <summary>The samples in one block.</summary>
    private const int BlockSamples = 64;

    /// <summary>The number of different ten-bit sample values.</summary>
    private const int SampleValues = 1_024;

    /// <summary>The seed for the generated plane.</summary>
    private const int Seed = 1_010;

    /// <summary>Checks full blocks and the padded block at the right edge.</summary>
    /// <param name="x">The block's first column.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(8)]
    [Arguments(12)]
    public async Task LoadBlock_VectorAndScalar_ProduceTheSameSamples(int x)
    {
        var samples = new ushort[Width * Height];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)random.Next(SampleValues);
        }

        var vector = Load(samples, x, vectorize: true);
        var scalar = Load(samples, x, vectorize: false);
        await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
    }

    /// <summary>Loads one block of the plane.</summary>
    /// <param name="samples">The plane samples.</param>
    /// <param name="x">The block's first column.</param>
    /// <param name="vectorize">Whether to load with vectors.</param>
    /// <returns>The centred block.</returns>
    private static float[] Load(ushort[] samples, int x, bool vectorize)
    {
        var block = new float[BlockSamples];
        ProResBlockTransform.LoadBlock(new(samples, Width, Height), x, 0, block, vectorize);
        return block;
    }
}
