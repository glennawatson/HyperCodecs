// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Flac;

/// <summary>Normalizes reconstructed sample planes into interleaved PCM.</summary>
internal static class FlacPcmOutput
{
    /// <summary>The number of planes in stereo.</summary>
    private const int Stereo = 2;

    /// <summary>Appends a block of normalised, interleaved PCM.</summary>
    /// <param name="planes">The reconstructed sample planes, with predictor padding.</param>
    /// <param name="header">The frame layout and original sample depth.</param>
    /// <param name="output">Receives the PCM.</param>
    internal static void Append(int[][] planes, in FlacFrameHeader header, PcmBuffer output)
    {
        var channels = header.Channels;
        var size = header.BlockSize;
        var scale = 1F / (1L << (header.BitsPerSample - 1));
        var samples = output.Append(size * channels);
        if (channels == Stereo)
        {
            WriteStereo(planes[0].AsSpan(FlacPredictors.Padding, size), planes[1].AsSpan(FlacPredictors.Padding, size), scale, samples, Vector128.IsHardwareAccelerated);
            return;
        }

        for (var channel = 0; channel < channels; channel++)
        {
            var plane = planes[channel].AsSpan(FlacPredictors.Padding, size);
            for (var index = 0; index < plane.Length; index++)
            {
                samples[(index * channels) + channel] = plane[index] * scale;
            }
        }
    }

    /// <summary>Combines both stereo channels while converting integers to floats.</summary>
    /// <param name="left">The left channel.</param>
    /// <param name="right">The right channel.</param>
    /// <param name="scale">The factor for the original PCM depth.</param>
    /// <param name="samples">The interleaved PCM output.</param>
    /// <param name="vectors">Whether to convert whole groups with vectors before the scalar tail; tests pass both values.</param>
    internal static void WriteStereo(ReadOnlySpan<int> left, ReadOnlySpan<int> right, float scale, Span<float> samples, bool vectors)
    {
        var index = vectors ? WriteStereoVectors(left, right, scale, samples) : 0;
        for (; index < left.Length; index++)
        {
            var pair = index * Stereo;
            samples[pair] = left[index] * scale;
            samples[pair + 1] = right[index] * scale;
        }
    }

    /// <summary>Converts and zips stereo output four sample pairs at a time.</summary>
    /// <param name="left">The left channel.</param>
    /// <param name="right">The right channel.</param>
    /// <param name="scale">The factor for the original PCM depth.</param>
    /// <param name="samples">The interleaved PCM output.</param>
    /// <returns>The number of sample pairs written.</returns>
    private static int WriteStereoVectors(ReadOnlySpan<int> left, ReadOnlySpan<int> right, float scale, Span<float> samples)
    {
        var index = 0;
        var width = Vector128<int>.Count;
        var scaleVector = Vector128.Create(scale);
        for (; index <= left.Length - width; index += width)
        {
            var leftBytes = (Vector128.ConvertToSingle(Vector128.Create(left[index..])) * scaleVector).AsByte();
            var rightBytes = (Vector128.ConvertToSingle(Vector128.Create(right[index..])) * scaleVector).AsByte();
            var pair = index * Stereo;
            VectorZip.LowerDoubleWords(leftBytes, rightBytes).AsSingle().CopyTo(samples[pair..]);
            VectorZip.UpperDoubleWords(leftBytes, rightBytes).AsSingle().CopyTo(samples[(pair + width)..]);
        }

        return index;
    }
}
