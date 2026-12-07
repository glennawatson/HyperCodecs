// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Dds;

/// <summary>Holds a precomputed shift and range for a contiguous channel mask.</summary>
/// <param name="Shift">The number of bits below the mask.</param>
/// <param name="Maximum">The largest extracted value, or zero for an absent channel.</param>
internal readonly record struct DdsMaskChannel(int Shift, ulong Maximum)
{
    /// <summary>Computes the extraction parameters from a validated mask.</summary>
    /// <param name="mask">The source channel mask.</param>
    /// <returns>The channel extraction parameters.</returns>
    internal static DdsMaskChannel Create(ulong mask)
    {
        var shift = BitOperations.TrailingZeroCount(mask);
        return new(shift, mask >> shift);
    }

    /// <summary>Extracts and scales a channel to eight bits.</summary>
    /// <param name="value">The packed pixel value.</param>
    /// <param name="fallback">The value for an absent channel.</param>
    /// <returns>The normalized channel.</returns>
    internal byte Extract(ulong value, byte fallback) =>
        Maximum == 0 ? fallback : (byte)(((((value >> Shift) & Maximum) * byte.MaxValue) + (Maximum >> 1)) / Maximum);
}
