// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>Generates deterministic values for benchmark input.</summary>
internal static class BenchmarkXorShift
{
    /// <summary>Advances a nonzero state by one xorshift32 step.</summary>
    /// <param name="state">The current generator state.</param>
    /// <returns>The next generator state and output value.</returns>
    internal static uint Next(uint state)
    {
        const int FirstShift = 13;
        const int SecondShift = 17;
        const int ThirdShift = 5;
        state ^= state << FirstShift;
        state ^= state >> SecondShift;
        return state ^ (state << ThirdShift);
    }
}
