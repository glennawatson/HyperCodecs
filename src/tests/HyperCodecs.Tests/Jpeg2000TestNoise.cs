// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Produces repeatable pseudo-random numbers for building test blocks.</summary>
internal static class Jpeg2000TestNoise
{
    /// <summary>The multiplier of the linear congruential generator.</summary>
    private const uint Multiplier = 1_664_525;

    /// <summary>The increment of the linear congruential generator.</summary>
    private const uint Increment = 1_013_904_223;

    /// <summary>The number of low bits discarded because their cycle is short.</summary>
    private const int DiscardedBits = 8;

    /// <summary>Advances the state and returns the next value.</summary>
    /// <param name="state">The generator state.</param>
    /// <param name="exclusiveMaximum">The upper bound of the result.</param>
    /// <returns>A value from zero up to but not including the bound.</returns>
    internal static int Next(ref uint state, int exclusiveMaximum)
    {
        state = unchecked((state * Multiplier) + Increment);
        return (int)((state >> DiscardedBits) % (uint)exclusiveMaximum);
    }

    /// <summary>Advances the state and returns a value inside a signed range.</summary>
    /// <param name="state">The generator state.</param>
    /// <param name="magnitude">The largest magnitude.</param>
    /// <returns>A value from minus the magnitude to the magnitude.</returns>
    internal static int Signed(ref uint state, int magnitude) => Next(ref state, magnitude + magnitude + 1) - magnitude;

    /// <summary>Fills a buffer with pseudo-random bytes.</summary>
    /// <param name="state">The generator state.</param>
    /// <param name="bytes">The buffer to fill.</param>
    /// <param name="exclusiveMaximum">The upper bound of each byte.</param>
    internal static void Fill(ref uint state, Span<byte> bytes, int exclusiveMaximum)
    {
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)Next(ref state, exclusiveMaximum);
        }
    }
}
