// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks that the vector and scalar row errors of the H.263 motion search agree.</summary>
public sealed class H263MotionSearchTests
{
    /// <summary>The seed for the generated planes.</summary>
    private const int Seed = 8_080;

    /// <summary>The rows the reference needs so a vertical neighbour is always present.</summary>
    private const int ReferenceRows = 3;

    /// <summary>Checks every fractional position and rounding mode of a row width.</summary>
    /// <param name="side">The samples in the row.</param>
    /// <returns>The comparison.</returns>
    [Test]
    [Arguments(8)]
    [Arguments(16)]
    public async Task RowError_VectorAndScalar_ProduceTheSameError(int side)
    {
        var stride = side + 1;
        var reference = new byte[stride * ReferenceRows];
        var source = new byte[side];
        var random = new SeededRandom(Seed + side);
        random.NextBytes(reference);
        random.NextBytes(source);
        for (var halfColumn = 0; halfColumn <= 1; halfColumn++)
        {
            for (var halfRow = 0; halfRow <= 1; halfRow++)
            {
                foreach (var roundsDown in new[] { false, true })
                {
                    var offset = 1 - halfColumn;
                    var row = halfRow * stride;
                    var vector = H263MotionSearch.RowError(source, reference, offset, halfColumn, row, roundsDown, vectorize: true);
                    var scalar = H263MotionSearch.RowError(source, reference, offset, halfColumn, row, roundsDown, vectorize: false);
                    await Assert.That(vector).IsEqualTo(scalar);
                }
            }
        }
    }
}
