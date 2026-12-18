// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Expands explicit and nonnegative implicit Modular palette entries.</summary>
internal static class JpegXlPalette
{
    /// <summary>Restores the channels represented by the first palette table, under ISO/IEC 18181-1:2024 clause H.6.4.</summary>
    /// <param name="transform">The palette channel range and entry count.</param>
    /// <param name="channels">The channel list with the encoded palette table first.</param>
    /// <param name="samples">The encoded and reconstructed channel values.</param>
    /// <param name="channelCount">The number of active channel descriptors.</param>
    /// <param name="nextOffset">The next unallocated location in inverse transform scratch storage.</param>
    /// <param name="cancellationToken">Cancels palette reconstruction.</param>
    internal static void Reverse(
        JpegXlTransform transform,
        Span<JpegXlChannel> channels,
        Span<int> samples,
        ref int channelCount,
        ref int nextOffset,
        CancellationToken cancellationToken)
    {
        var table = channels[0];
        channels[1..channelCount].CopyTo(channels);
        channelCount--;
        var index = channels[transform.Start];
        channels[(transform.Start + 1)..channelCount].CopyTo(channels[(transform.Start + transform.Channels)..]);
        channelCount += transform.Channels - 1;
        for (var component = 0; component < transform.Channels; component++)
        {
            var outputOffset = index.Offset;
            if (component + 1 < transform.Channels)
            {
                outputOffset = nextOffset;
                nextOffset += index.Length;
            }

            channels[transform.Start + component] = index with { Offset = outputOffset };
            Expand(
                samples.Slice(index.Offset, index.Length),
                samples.Slice(table.Offset + (component * transform.Variant), transform.Variant),
                samples.Slice(outputOffset, index.Length),
                component,
                cancellationToken);
        }
    }

    /// <summary>Maps explicit and implicit indices to samples for one channel.</summary>
    /// <param name="indices">The source palette indices.</param>
    /// <param name="table">The explicit values for this channel.</param>
    /// <param name="output">The reconstructed samples.</param>
    /// <param name="component">The component in the palette.</param>
    /// <param name="cancellationToken">Cancels palette reconstruction.</param>
    private static void Expand(ReadOnlySpan<int> indices, ReadOnlySpan<int> table, Span<int> output, int component, CancellationToken cancellationToken)
    {
        const int CancellationStride = 256;
        for (var position = 0; position < indices.Length; position++)
        {
            if ((position & (CancellationStride - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var index = indices[position];
            JpegXlHeader.RequireSupported(index >= 0, "implicit delta palettes");
            output[position] = index < table.Length ? table[index] : Implicit(index - table.Length, component);
        }
    }

    /// <summary>Derives an eight-bit colour from the implicit palette grids in clause H.6.4.</summary>
    /// <param name="index">The index relative to the start of the implicit palette.</param>
    /// <param name="component">The channel to reconstruct.</param>
    /// <returns>The reconstructed sample.</returns>
    private static int Implicit(int index, int component)
    {
        const int SmallPalette = 64;
        const int SmallBase = 4;
        const int LargeBase = 5;
        const int SmallBias = 32;
        if (index < SmallPalette)
        {
            return (((index >> (component * JpegXlBits.Selector)) % SmallBase) * byte.MaxValue / SmallBase) + SmallBias;
        }

        index -= SmallPalette;
        for (var channel = 0; channel < component; channel++)
        {
            index /= LargeBase;
        }

        return (index % LargeBase) * byte.MaxValue / SmallBase;
    }
}
