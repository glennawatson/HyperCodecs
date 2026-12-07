// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Tests;

/// <summary>Builds deterministic input for lossless FLAC tests and benchmarks.</summary>
internal static class FlacEncoderInput
{
    /// <summary>The bits in an input PCM word.</summary>
    private const int WordBits = 32;

    /// <summary>Creates correlated tones for each channel.</summary>
    /// <param name="frames">The samples per channel.</param>
    /// <param name="channels">The number of interleaved channels.</param>
    /// <param name="depth">The number of signed bits in each sample.</param>
    /// <returns>The integer PCM.</returns>
    internal static int[] Tone(int frames, int channels, int depth)
    {
        const double PeriodScale = 31;
        const double ChannelOffset = 0.014;
        const double Loudness = 0.5;
        var input = new int[frames * channels];
        var shift = WordBits - depth;
        for (var frame = 0; frame < frames; frame++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                var angle = (frame + (channel * ChannelOffset)) / PeriodScale;
                input[(frame * channels) + channel] = (int)(Math.Sin(angle) * int.MaxValue * Loudness) >> shift;
            }
        }

        return input;
    }

    /// <summary>Creates a noncorrelated block including the exact extrema of the selected depth.</summary>
    /// <param name="frames">The samples per channel.</param>
    /// <param name="channels">The number of interleaved channels.</param>
    /// <param name="depth">The number of signed bits in each sample.</param>
    /// <param name="seed">The seed for the repeated fixture.</param>
    /// <returns>The integer PCM.</returns>
    internal static int[] Noise(int frames, int channels, int depth, int seed)
    {
        var random = new SeededRandom(seed);
        var input = new int[frames * channels];
        random.NextBytes(MemoryMarshal.AsBytes(input.AsSpan()));
        var shift = WordBits - depth;
        for (var index = 0; index < input.Length; index++)
        {
            input[index] >>= shift;
        }

        input[0] = int.MinValue >> shift;
        input[^1] = int.MaxValue >> shift;
        return input;
    }
}
