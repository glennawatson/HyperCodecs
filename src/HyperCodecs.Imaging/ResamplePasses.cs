// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Brings the source rows a result row needs into the ring, weighing each across once.</summary>
internal static class ResamplePasses
{
    /// <summary>Applies centred weights in place, optionally sharpening with the difference from the blur.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The pixel layout.</param>
    /// <param name="resample">The weights and optional unsharp mask.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Centred(Span<byte> pixels, ImageBufferLayout layout, in CentredResample resample, CancellationToken cancellationToken)
    {
        var (table, blurred, amount) = resample;
        var (width, height) = layout.Size;
        var rowBytes = width * FramePixel.Bytes;
        using var across = ResampleAxis.CreateCentred(width, table);
        using var down = ResampleAxis.CreateCentred(height, table);
        using var ring = ResampleRing.Rent(down.Taps, rowBytes, rowBytes);
        var axes = new ResampleAxes(across, down);
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var weights = Gather(pixels, layout, axes, ring, row);
            var destination = FrameLayout.Row(pixels, layout, row);
            ResampleRows.Down(ring.Rows, ring.Offsets[..weights.Length], weights, amount == 0 ? destination : blurred);
            if (amount != 0)
            {
                SharpenRows.Apply(destination, blurred, amount);
            }
        }
    }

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
