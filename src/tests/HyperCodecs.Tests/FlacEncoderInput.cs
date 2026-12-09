// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Tests;

/// <summary>Builds deterministic input for lossless FLAC tests and benchmarks.</summary>
internal static class FlacEncoderInput
{
    /// <summary>The channels of shaped input.</summary>
    private const int StereoChannels = 2;

    /// <summary>The bits of a shaped input sample.</summary>
    private const int StereoDepth = 16;

    /// <summary>The bit of a frame number that makes the right channel of the square change at half the rate of the left.</summary>
    private const int Second = 2;

    /// <summary>The value of a constant shaped channel.</summary>
    private const int Level = 0x1234;

    /// <summary>The mask of the low byte, which wasted-bits sound leaves zero.</summary>
    private const int LowByte = 0xFF;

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

    /// <summary>Creates 16 bit stereo input of a shape that steers the encoder to a particular coding.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="frames">The samples per channel.</param>
    /// <returns>The integer PCM, left and right interleaved.</returns>
    internal static int[] Shaped(EncoderSignal shape, int frames)
    {
        var tone = Tone(frames, StereoChannels, StereoDepth);
        for (var frame = 0; frame < frames; frame++)
        {
            var left = tone[frame * StereoChannels];
            var right = tone[(frame * StereoChannels) + 1];
            (tone[frame * StereoChannels], tone[(frame * StereoChannels) + 1]) = shape switch
            {
                EncoderSignal.Silence => (0, 0),
                EncoderSignal.Constant => (Level, -Level),
                EncoderSignal.WastedBits => (left & ~LowByte, right & ~LowByte),
                EncoderSignal.IdenticalChannels => (left, left),
                EncoderSignal.OppositeChannels => (left, -left - 1),
                EncoderSignal.RightSilent => (left, 0),
                EncoderSignal.LeftSilent => (0, right),
                _ => ((frame & 1) == 0 ? short.MaxValue : short.MinValue, (frame & Second) == 0 ? short.MaxValue : short.MinValue),
            };
        }

        return tone;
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
