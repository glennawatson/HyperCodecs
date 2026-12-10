// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Brings the source rows a result row needs into the ring, weighing each across once.</summary>
internal static class ResamplePasses
{
    /// <summary>
    /// Makes sure every source row of one result row is in the ring, already weighed across, and records where each starts.
    /// Rows already in the ring are not read again. Because a result row only ever needs rows at or after the earliest one still in the
    /// ring, a same-size pass may write each result row back over the source once this returns.
    /// </summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="layout">The source layout.</param>
    /// <param name="axes">The horizontal and vertical weights.</param>
    /// <param name="ring">The ring.</param>
    /// <param name="row">The result row.</param>
    /// <returns>The vertical weights of the result row; <see cref="ResampleRing.Offsets"/> holds where each weighted row starts.</returns>
    internal static ReadOnlySpan<float> Gather(ReadOnlySpan<byte> source, ImageBufferLayout layout, in ResampleAxes axes, in ResampleRing ring, int row)
    {
        var (across, down) = axes;
        var first = down.Starts[row];
        var weights = down.Weights.Slice(row * down.Taps, down.Counts[row]);
        var offsets = ring.Offsets;
        for (var tap = 0; tap < weights.Length; tap++)
        {
            var line = first + tap;
            offsets[tap] = ring.Offset(line);
            if (ring.Holds(line))
            {
                continue;
            }

            ResampleRows.Widen(FrameLayout.Row(source, layout, line), ring.Source);
            ResampleRows.Across(ring.Source, across, ring.Row(line));
            ring.Hold(line);
        }

        return weights;
    }
}
