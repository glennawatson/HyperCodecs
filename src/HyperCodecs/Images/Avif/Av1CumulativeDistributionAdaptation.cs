// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Applies the cumulative distribution update specified by AV1 §8.2.6.</summary>
internal static class Av1CumulativeDistributionAdaptation
{
    /// <summary>The saturated observation count and second rate change.</summary>
    internal const int Limit = 32;

    /// <summary>The base adaptation rate before accounting for the alphabet and observations.</summary>
    private const int InitialRate = 3;

    /// <summary>The maximum rate increment for the alphabet size.</summary>
    private const int MaximumSizeRate = 2;

    /// <summary>The observation count at the first rate change.</summary>
    private const int FirstThreshold = 16;

    /// <summary>Adapts a distribution toward the latest symbol.</summary>
    /// <param name="cumulativeDistribution">The ascending cumulative probabilities.</param>
    /// <param name="count">The observation count.</param>
    /// <param name="symbol">The decoded symbol.</param>
    internal static void Update(Span<ushort> cumulativeDistribution, ref byte count, int symbol)
    {
        var rate = Rate(count, Math.Min(BitOperations.Log2((uint)cumulativeDistribution.Length), MaximumSizeRate));
        for (var index = 0; index < cumulativeDistribution.Length - 1; index++)
        {
            cumulativeDistribution[index] = (ushort)Toward(cumulativeDistribution[index], index < symbol ? 0 : Av1SymbolReader.Scale, rate);
        }

        count = (byte)Math.Min(count + 1, Limit);
    }

    /// <summary>Calculates the rate from the context's observation count and alphabet size.</summary>
    /// <param name="count">The observation count.</param>
    /// <param name="sizeRate">The capped base-two logarithm of the alphabet size.</param>
    /// <returns>The right shift used by the update.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Rate(int count, int sizeRate) => InitialRate + sizeRate + (count >= FirstThreshold ? 1 : 0) + (count >= Limit ? 1 : 0);

    /// <summary>Moves a probability toward a target without rounding away from zero.</summary>
    /// <param name="probability">The current probability.</param>
    /// <param name="target">The target probability.</param>
    /// <param name="rate">The adaptation shift count.</param>
    /// <returns>The updated cumulative probability.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Toward(int probability, int target, int rate)
    {
        var delta = target - probability;
        return probability + (delta >= 0 ? delta >> rate : -(-delta >> rate));
    }
}
