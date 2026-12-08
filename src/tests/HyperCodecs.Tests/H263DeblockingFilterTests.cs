// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar paths of the H.263 deblocking filter give the same samples.</summary>
public sealed class H263DeblockingFilterTests
{
    /// <summary>The samples per row of the test plane.</summary>
    private const int Stride = 16;

    /// <summary>The rows in the test plane.</summary>
    private const int Rows = 4;

    /// <summary>The row holding the first sample below the edge.</summary>
    private const int EdgeRow = 2;

    /// <summary>The first sample value of the smooth ramp.</summary>
    private const int BaseSample = 100;

    /// <summary>The number of different noise levels added to the ramp.</summary>
    private const int NoiseLevels = 14;

    /// <summary>The largest filter strength in Table J.2.</summary>
    private const int MaximumStrength = 12;

    /// <summary>The seed for the generated planes.</summary>
    private const int Seed = 2_024;

    /// <summary>Checks that the vector filter matches the scalar filter for every strength.</summary>
    /// <param name="count">The samples along the edge.</param>
    /// <returns>The comparison.</returns>
    [Test]
    [Arguments(8)]
    [Arguments(16)]
    public async Task FilterEdge_VectorAndScalar_ProduceTheSameSamples(int count)
    {
        var random = new SeededRandom(Seed + count);
        var changed = false;
        for (var strength = 1; strength <= MaximumStrength; strength++)
        {
            var original = new byte[Stride * Rows];
            for (var index = 0; index < original.Length; index++)
            {
                original[index] = (byte)(BaseSample + random.Next(NoiseLevels));
            }

            var vector = (byte[])original.Clone();
            var scalar = (byte[])original.Clone();
            H263DeblockingFilter.FilterEdge(vector, EdgeRow * Stride, count, Stride, 1, strength, vectorize: true);
            H263DeblockingFilter.FilterEdge(scalar, EdgeRow * Stride, count, Stride, 1, strength, vectorize: false);
            changed |= !scalar.AsSpan().SequenceEqual(original);
            await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
        }

        await Assert.That(changed).IsTrue();
    }

    /// <summary>Checks that a zero strength leaves the plane untouched.</summary>
    /// <returns>The comparison.</returns>
    [Test]
    public async Task FilterEdge_ZeroStrength_LeavesTheSamplesAlone()
    {
        var original = new byte[Stride * Rows];
        new SeededRandom(Seed).NextBytes(original);
        var plane = (byte[])original.Clone();
        H263DeblockingFilter.FilterEdge(plane, EdgeRow * Stride, Stride, Stride, 1, 0, vectorize: true);
        await Assert.That(plane.AsSpan().SequenceEqual(original)).IsTrue();
    }
}
