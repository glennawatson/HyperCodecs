// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>An ASF index reduced to what seeking needs: the file offset of a key frame packet at each step of time.</summary>
/// <param name="Offsets">The file offset of the packet at each step, or -1 where the index has no entry; a pooled list the container gives back.</param>
/// <param name="IntervalSeconds">The seconds between steps.</param>
internal readonly record struct AsfSeekIndex(ContainerPooledList<long> Offsets, double IntervalSeconds)
{
    /// <summary>Finds the packet a seek to a time starts reading from.</summary>
    /// <param name="seconds">The time in seconds from the start of playback.</param>
    /// <returns>The file offset of the packet, or 0 when the index has no entry at or before the time.</returns>
    internal long OffsetAt(double seconds)
    {
        var offsets = Offsets.Items;
        var step = Math.Max(seconds, 0) / IntervalSeconds;
        var slot = step >= offsets.Length ? offsets.Length - 1 : (int)step;
        while (slot >= 0 && offsets[slot] < 0)
        {
            slot--;
        }

        return slot < 0 ? 0 : offsets[slot];
    }
}
