// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar interpolation of H.263 motion compensation give identical samples.</summary>
public sealed class H263MotionTests
{
    /// <summary>The seed for the generated planes.</summary>
    private const int Seed = 3_131;

    /// <summary>The extra rows the plane needs below the block for vertical interpolation.</summary>
    private const int ExtraRows = 2;

    /// <summary>The block sides that take the vector path, plus one that never does.</summary>
    private const int OddSide = 4;

    /// <summary>Checks every fractional position and rounding mode of a block side.</summary>
    /// <param name="side">The samples per row and rows in the block.</param>
    /// <returns>The comparison.</returns>
    [Test]
    [Arguments(8)]
    [Arguments(16)]
    [Arguments(OddSide)]
    public async Task PredictRows_VectorAndScalar_ProduceTheSameSamples(int side)
    {
        var stride = side + 1;
        var source = new byte[stride * (side + ExtraRows)];
        new SeededRandom(Seed + side).NextBytes(source);
        for (var x = 0; x <= 1; x++)
        {
            for (var y = 0; y <= 1; y++)
            {
                foreach (var roundsDown in new[] { false, true })
                {
                    var vector = new H263MotionVector(x, y);
                    var wide = new byte[source.Length];
                    var scalar = new byte[source.Length];
                    H263Motion.PredictRows(source, wide, stride, side, vector, roundsDown, vectorize: true);
                    H263Motion.PredictRows(source, scalar, stride, side, vector, roundsDown, vectorize: false);
                    await Assert.That(wide.AsSpan().SequenceEqual(scalar)).IsTrue();
                }
            }
        }
    }
}
