// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>The row steps of a convolution: widen a padded source row, add each weighted tap, then round back to bytes.</summary>
internal static class ConvolveRows
{
    /// <summary>The floats summed at a time, as in the resample's vertical pass, so the sum block stays in the first-level cache.</summary>
    private const int BlockFloats = 4096;

    /// <summary>The largest channel value.</summary>
    private const float ChannelMax = byte.MaxValue;

    /// <summary>Widens one source row into its slot, repeating the edge pixels into the padding.</summary>
    /// <param name="pixels">The image.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="ring">The ring.</param>
    /// <param name="row">The source row, clamped to the image.</param>
    internal static void Load(ReadOnlySpan<byte> pixels, ImageBufferLayout layout, in ConvolveRing ring, int row)
    {
        var source = FrameLayout.Row(pixels, layout, Math.Clamp(row, 0, layout.Size.Height - 1));
        if (ring.Kernel.PreserveAlpha)
        {
            var straight = ring.Straight.AsSpan(0, source.Length);
            PremultipliedAlpha.Unpremultiply(source, straight);
            source = straight;
        }

        var slot = ring.Slot(row);
        var pad = (ring.Kernel.Width >> 1) * FramePixel.Bytes;
        ResampleRows.Widen(source, slot.Slice(pad, source.Length));
        var first = slot.Slice(pad, FramePixel.Bytes);
        var last = slot.Slice(pad + source.Length - FramePixel.Bytes, FramePixel.Bytes);
        for (var at = 0; at < pad; at += FramePixel.Bytes)
        {
            first.CopyTo(slot[at..]);
            last.CopyTo(slot[(pad + source.Length + at)..]);
        }
    }

    /// <summary>
    /// Adds every tap into the sum row, block by block. The kernel is turned half a circle, as convolution defines, so the top left
    /// weight meets the pixel to the bottom right.
    /// </summary>
    /// <param name="ring">The ring.</param>
    /// <param name="row">The result row.</param>
    /// <param name="sum">The sum row.</param>
    internal static void Sum(in ConvolveRing ring, int row, Span<float> sum)
    {
        var kernel = ring.Kernel;
        var weights = kernel.Weights;
        var reachDown = kernel.Height >> 1;
        for (var start = 0; start < sum.Length; start += BlockFloats)
        {
            var block = sum.Slice(start, Math.Min(BlockFloats, sum.Length - start));
            block.Clear();
            for (var down = 0; down < kernel.Height; down++)
            {
                var slot = ring.Slot(row - reachDown + down);
                var weightRow = weights.Slice((kernel.Height - 1 - down) * kernel.Width, kernel.Width);
                for (var across = 0; across < kernel.Width; across++)
                {
                    var weight = weightRow[kernel.Width - 1 - across];
                    if (weight != 0)
                    {
                        ResampleRows.AddScaled(slot.Slice(start + (across * FramePixel.Bytes), block.Length), weight, block);
                    }
                }
            }
        }
    }

    /// <summary>Divides, adds the bias, clamps, rounds and writes the result row.</summary>
    /// <param name="sum">The sum row.</param>
    /// <param name="kernel">The kernel.</param>
    /// <param name="target">The result row's bytes, which still hold the source row.</param>
    internal static void Finish(ReadOnlySpan<float> sum, ImageKernel kernel, Span<byte> target)
    {
        var scale = Vector128.Create(1 / kernel.Divisor);
        var bias = kernel.Bias * ChannelMax;
        var alphaLane = Vector128.Create(0, 0, 0, -1).AsSingle();
        var preserve = kernel.PreserveAlpha;
        var colourLanes = Vector128.ConditionalSelect(alphaLane, Vector128<float>.Zero, Vector128<float>.One);
        var colourBias = Vector128.Create(bias / ChannelMax) * colourLanes;
        ref var from = ref MemoryMarshal.GetReference(sum);
        for (var at = 0; at < target.Length; at += FramePixel.Bytes)
        {
            var value = Vector128.LoadUnsafe(ref from, (nuint)at) * scale;
            value = preserve
                ? Vector128.ConditionalSelect(alphaLane, Vector128.Create(ChannelMax), value + Vector128.Create(bias))
                : value + (colourBias * Vector128.Shuffle(value, Vector128.Create(FramePixel.AlphaIndex)));
            var rounded = ResampleRows.Round(value);
            var alpha = target[at + FramePixel.AlphaIndex];
            target[at] = (byte)rounded.GetElement(0);
            target[at + 1] = (byte)rounded.GetElement(1);
            target[at + FramePixel.AlphaIndex - 1] = (byte)rounded.GetElement(FramePixel.AlphaIndex - 1);
            target[at + FramePixel.AlphaIndex] = preserve ? alpha : (byte)rounded.GetElement(FramePixel.AlphaIndex);
        }

        if (preserve)
        {
            PremultipliedAlpha.Premultiply(target, target);
        }
    }
}
