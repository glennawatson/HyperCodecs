// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The choices a test frame makes before it is written: how each subband is quantized and how its scale factors are shared.</summary>
internal sealed class Mp2TestFramePlan
{
    /// <summary>The subbands of a frame.</summary>
    internal const int Subbands = 32;

    /// <summary>The scale factors of each subband of a layer 2 frame.</summary>
    internal const int Parts = 3;

    /// <summary>The most channels in a frame.</summary>
    private const int MostChannels = 2;

    /// <summary>Initializes a new instance of the <see cref="Mp2TestFramePlan"/> class.</summary>
    /// <param name="channels">The channels in the frame.</param>
    /// <param name="table">The allocation table of a layer 2 frame, or 0.</param>
    /// <param name="subbandLimit">The subbands the frame codes.</param>
    /// <param name="bound">The first subband the channels share.</param>
    internal Mp2TestFramePlan(int channels, int table, int subbandLimit, int bound)
    {
        Channels = channels;
        Table = table;
        SubbandLimit = subbandLimit;
        Bound = bound;
    }

    /// <summary>Gets the channels in the frame.</summary>
    internal int Channels { get; }

    /// <summary>Gets the allocation table of a layer 2 frame, or 0.</summary>
    internal int Table { get; }

    /// <summary>Gets the subbands the frame codes.</summary>
    internal int SubbandLimit { get; }

    /// <summary>Gets the first subband the channels share.</summary>
    internal int Bound { get; }

    /// <summary>Gets the allocation code of each subband of each channel.</summary>
    internal int[] Allocation { get; } = new int[MostChannels * Subbands];

    /// <summary>Gets the scale factor selection code of each subband of each channel.</summary>
    internal int[] Selection { get; } = new int[MostChannels * Subbands];

    /// <summary>Gets the scale factor indexes, three for each subband of each channel.</summary>
    internal int[] Scalefactors { get; } = new int[MostChannels * Subbands * Parts];

    /// <summary>Lowers the largest allocation by one, which makes the frame smaller.</summary>
    /// <returns>Whether any allocation was left to lower.</returns>
    internal bool ReduceLargest()
    {
        var largest = 0;
        var largestSubband = -1;
        for (var subband = 0; subband < SubbandLimit; subband++)
        {
            var candidate = Math.Max(Allocation[subband], Channels > 1 ? Allocation[Subbands + subband] : 0);
            if (candidate <= largest)
            {
                continue;
            }

            largest = candidate;
            largestSubband = subband;
        }

        if (largestSubband < 0)
        {
            return false;
        }

        LowerAt(largestSubband, largest);
        return true;
    }

    /// <summary>Lowers the allocations of a subband that match a value, and the shared channel with them.</summary>
    /// <param name="subband">The subband.</param>
    /// <param name="value">The value to lower.</param>
    private void LowerAt(int subband, int value)
    {
        for (var channel = 0; channel < Channels; channel++)
        {
            var index = (channel * Subbands) + subband;
            if (Allocation[index] == value || subband >= Bound)
            {
                Allocation[index] = Math.Max(0, Allocation[index] - 1);
            }
        }
    }
}
