// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar paths of the H.263 coefficient clipping give the same values.</summary>
public sealed class H263IntraHistoryTests
{
    /// <summary>The coefficients in one block.</summary>
    private const int BlockCoefficients = 64;

    /// <summary>The magnitude range of the generated coefficients, beyond the legal limits.</summary>
    private const int Range = 8_192;

    /// <summary>The seed for the generated coefficients.</summary>
    private const int Seed = 9_001;

    /// <summary>The number of blocks compared.</summary>
    private const int Blocks = 32;

    /// <summary>Checks that the vector clip matches the scalar clip on out-of-range coefficients.</summary>
    /// <returns>The comparison.</returns>
    [Test]
    public async Task ClipCoefficients_VectorAndScalar_ProduceTheSameValues()
    {
        var random = new SeededRandom(Seed);
        for (var block = 0; block < Blocks; block++)
        {
            var vector = new int[BlockCoefficients];
            for (var index = 0; index < vector.Length; index++)
            {
                vector[index] = random.Next(-Range, Range);
            }

            var scalar = (int[])vector.Clone();
            H263IntraHistory.ClipCoefficients(vector, vectorize: true);
            H263IntraHistory.ClipCoefficients(scalar, vectorize: false);
            await Assert.That(vector.AsSpan().SequenceEqual(scalar)).IsTrue();
        }
    }
}
