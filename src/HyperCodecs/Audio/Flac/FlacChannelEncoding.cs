// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Flac;

/// <summary>Prepares independent and stereo-decorrelated channel planes as specified in RFC 9639 §4.2.</summary>
internal static class FlacChannelEncoding
{
    /// <summary>The plane containing the channel difference.</summary>
    internal const int SidePlane = 2;

    /// <summary>The plane containing the rounded-down midpoint.</summary>
    internal const int MidPlane = 3;

    /// <summary>The number of planes needed to evaluate all stereo assignments.</summary>
    internal const int StereoPlanes = MidPlane + 1;

    /// <summary>The number of original stereo channels.</summary>
    internal const int Stereo = 2;

    /// <summary>Copies interleaved samples to contiguous planes, optionally producing stereo alternatives.</summary>
    /// <param name="samples">One block of interleaved PCM.</param>
    /// <param name="planes">Contiguous plane storage, one run per channel or alternative.</param>
    /// <param name="channels">The original channel count.</param>
    /// <param name="size">The number of samples per channel.</param>
    /// <param name="stereoAlternatives">True if the channel difference fits in a signed 32-bit word.</param>
    internal static void Gather(ReadOnlySpan<int> samples, Span<int> planes, int channels, int size, bool stereoAlternatives)
    {
        if (channels == Stereo)
        {
            GatherStereo(samples, planes, size, stereoAlternatives, Vector128.IsHardwareAccelerated);
            return;
        }

        for (var channel = 0; channel < channels; channel++)
        {
            var plane = planes.Slice(channel * size, size);
            var source = channel;
            for (var index = 0; index < size; index++)
            {
                plane[index] = samples[source];
                source += channels;
            }
        }
    }

    /// <summary>Separates stereo and optionally computes the midpoint and difference in the same pass.</summary>
    /// <param name="samples">The block's interleaved left and right samples.</param>
    /// <param name="planes">The consecutive candidate planes.</param>
    /// <param name="size">Samples per plane.</param>
    /// <param name="stereoAlternatives">True if the two decorrelated planes are required.</param>
    /// <param name="vectors">Whether to build whole groups with vectors before the scalar tail; tests pass both values.</param>
    internal static void GatherStereo(ReadOnlySpan<int> samples, Span<int> planes, int size, bool stereoAlternatives, bool vectors)
    {
        var index = vectors ? GatherStereoVectors(samples, planes, size, stereoAlternatives) : 0;
        for (; index < size; index++)
        {
            var pair = index * Stereo;
            var left = samples[pair];
            var right = samples[pair + 1];
            planes[index] = left;
            planes[size + index] = right;
            if (!stereoAlternatives)
            {
                continue;
            }

            planes[(SidePlane * size) + index] = left - right;
            planes[(MidPlane * size) + index] = (left + right) >> 1;
        }
    }

    /// <summary>Builds the candidate stereo planes in vector groups.</summary>
    /// <param name="samples">The interleaved left and right samples.</param>
    /// <param name="planes">The consecutive candidate planes.</param>
    /// <param name="size">Samples per plane.</param>
    /// <param name="stereoAlternatives">True if the two decorrelated planes are required.</param>
    /// <returns>The number of pairs read.</returns>
    private static int GatherStereoVectors(ReadOnlySpan<int> samples, Span<int> planes, int size, bool stereoAlternatives)
    {
        ref var input = ref MemoryMarshal.GetReference(samples);
        ref var output = ref MemoryMarshal.GetReference(planes);
        var width = Vector128<int>.Count;
        var sides = SidePlane * size;
        var mids = MidPlane * size;
        var index = 0;
        for (; index <= size - width; index += width)
        {
            var pair = index * Stereo;
            var first = Vector128.LoadUnsafe(ref input, (nuint)pair);
            var second = Vector128.LoadUnsafe(ref input, (nuint)(pair + width));
            VectorUnzip.SeparateDoubleWords(first.AsByte(), second.AsByte(), out var left, out var right);
            var leftSamples = left.AsInt32();
            var rightSamples = right.AsInt32();
            leftSamples.StoreUnsafe(ref output, (nuint)index);
            rightSamples.StoreUnsafe(ref output, (nuint)(size + index));
            if (!stereoAlternatives)
            {
                continue;
            }

            (leftSamples - rightSamples).StoreUnsafe(ref output, (nuint)(sides + index));
            ((leftSamples + rightSamples) >> 1).StoreUnsafe(ref output, (nuint)(mids + index));
        }

        return index;
    }
}
