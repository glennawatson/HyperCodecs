// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks that the scalar and vector interior filters of VP8 inter prediction agree.</summary>
public sealed class Vp8InterpolateTests
{
    /// <summary>The number of reference samples.</summary>
    private const int Samples = 64;

    /// <summary>The step between the generated samples.</summary>
    private const int SampleStep = 29;

    /// <summary>Checks that the scalar and vector paths give the same row for long and short outputs.</summary>
    /// <param name="length">The number of output samples.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(8)]
    [Arguments(3)]
    public async Task Interior_ScalarAndVector_Agree(int length)
    {
        short[] taps = [0, -6, 123, 12, -1, 0];
        var input = new byte[Samples];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = (byte)(index * SampleStep);
        }

        var scalar = new byte[length];
        var vector = new byte[length];
        Vp8Interpolate.Interior(input, scalar, taps, 0, 1, vector: false);
        Vp8Interpolate.Interior(input, vector, taps, 0, 1, vector: true);
        await Assert.That(scalar.SequenceEqual(vector)).IsTrue();
    }
}
