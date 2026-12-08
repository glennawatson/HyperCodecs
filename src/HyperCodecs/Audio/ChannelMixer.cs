// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Audio;

/// <summary>
/// Mixes interleaved sound of any number of channels down to a left and a right channel with the ITU-R BS.775 weights. Channels follow
/// the WAVE order for their count: left, right, centre, low frequency (6 or more), then the rear and side channels. The centre and a
/// rear centre are mixed into both sides at -3 dB, each other channel into its own side at -3 dB, and the low frequency channel is
/// left out because the output has no speaker for it.
/// </summary>
public static class ChannelMixer
{
    /// <summary>The weight of a channel that is shared between both sides, which is -3 dB.</summary>
    private const float SharedWeight = 0.70710678F;

    /// <summary>The number of channels of mono sound.</summary>
    private const int Mono = 1;

    /// <summary>The number of channels of stereo sound.</summary>
    private const int Stereo = 2;

    /// <summary>The number of channels of sound with a centre and no surrounds.</summary>
    private const int ThreeChannels = 3;

    /// <summary>The number of channels of four channel sound.</summary>
    private const int FourChannels = 4;

    /// <summary>The number of channels of sound with a centre and two surrounds.</summary>
    private const int FiveChannels = 5;

    /// <summary>The number of channels of 5.1 sound.</summary>
    private const int SixChannels = 6;

    /// <summary>The number of channels of 6.1 sound.</summary>
    private const int SevenChannels = 7;

    /// <summary>The number of channels of 7.1 sound.</summary>
    private const int EightChannels = 8;

    /// <summary>The index of the right channel.</summary>
    private const int Right = 1;

    /// <summary>The index of the third channel.</summary>
    private const int Third = 2;

    /// <summary>The index of the fourth channel.</summary>
    private const int Fourth = 3;

    /// <summary>The index of the fifth channel.</summary>
    private const int Fifth = 4;

    /// <summary>The index of the sixth channel.</summary>
    private const int Sixth = 5;

    /// <summary>The index of the seventh channel.</summary>
    private const int Seventh = 6;

    /// <summary>The index of the eighth channel.</summary>
    private const int Eighth = 7;

    /// <summary>The index of a channel the layout does not have.</summary>
    private const int None = -1;

    /// <summary>Mixes sound to two channels, with the channels in the standard order for their count.</summary>
    /// <param name="input">The interleaved samples; a whole number of frames.</param>
    /// <param name="channels">The number of channels in <paramref name="input"/>.</param>
    /// <param name="left">Receives the left channel, one sample for each frame.</param>
    /// <param name="right">Receives the right channel, one sample for each frame.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channels"/> is below 1.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Mix(ReadOnlySpan<float> input, int channels, Span<float> left, Span<float> right) =>
        Mix(input, channels, ChannelLayout.Standard, left, right);

    /// <summary>Mixes sound to two channels.</summary>
    /// <param name="input">The interleaved samples; a whole number of frames.</param>
    /// <param name="channels">The number of channels in <paramref name="input"/>.</param>
    /// <param name="layout">What the channels are, which matters for four and eight channels.</param>
    /// <param name="left">Receives the left channel, one sample for each frame.</param>
    /// <param name="right">Receives the right channel, one sample for each frame.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channels"/> is below 1.</exception>
    public static void Mix(ReadOnlySpan<float> input, int channels, ChannelLayout layout, Span<float> left, Span<float> right)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channels, Mono);
        var frames = input.Length / channels;
        switch (channels)
        {
            case Mono:
            {
                for (var frame = 0; frame < frames; frame++)
                {
                    left[frame] = input[frame];
                    right[frame] = input[frame];
                }

                break;
            }

            case Stereo:
            {
                for (var frame = 0; frame < frames; frame++)
                {
                    left[frame] = input[frame * Stereo];
                    right[frame] = input[(frame * Stereo) + Right];
                }

                break;
            }

            default:
            {
                MixMany(input, channels, frames, PlacesOf(channels, layout), left, right);
                break;
            }
        }
    }

    /// <summary>Mixes sound of more than two channels.</summary>
    /// <param name="input">The interleaved samples.</param>
    /// <param name="channels">The number of channels.</param>
    /// <param name="frames">The number of frames.</param>
    /// <param name="places">Where the channels other than left and right are.</param>
    /// <param name="left">Receives the left channel.</param>
    /// <param name="right">Receives the right channel.</param>
    private static void MixMany(ReadOnlySpan<float> input, int channels, int frames, Places places, Span<float> left, Span<float> right)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            var at = frame * channels;
            var shared = 0F;
            var leftSide = input[at];
            var rightSide = input[at + Right];
            if (places.Centre != None)
            {
                shared += input[at + places.Centre] * SharedWeight;
            }

            if (places.RearCentre != None)
            {
                shared += input[at + places.RearCentre] * SharedWeight;
            }

            if (places.LeftFirst != None)
            {
                leftSide += input[at + places.LeftFirst] * SharedWeight;
                rightSide += input[at + places.RightFirst] * SharedWeight;
            }

            if (places.LeftSecond != None)
            {
                leftSide += input[at + places.LeftSecond] * SharedWeight;
                rightSide += input[at + places.RightSecond] * SharedWeight;
            }

            left[frame] = leftSide + shared;
            right[frame] = rightSide + shared;
        }
    }

    /// <summary>Finds where the channels other than left and right are in a layout.</summary>
    /// <param name="channels">The number of channels.</param>
    /// <param name="layout">What the channels are.</param>
    /// <returns>The places.</returns>
    private static Places PlacesOf(int channels, ChannelLayout layout) =>
        channels switch
        {
            ThreeChannels => new(Third, None, None, None, None, None),
            FourChannels when layout == ChannelLayout.CentreAndRearCentre => new(Third, Fourth, None, None, None, None),
            FourChannels => new(None, None, Third, Fourth, None, None),
            FiveChannels => new(Third, None, Fourth, Fifth, None, None),
            SixChannels => new(Third, None, Fifth, Sixth, None, None),
            SevenChannels => new(Third, Fifth, Sixth, Seventh, None, None),
            EightChannels => new(Third, None, Fifth, Sixth, Seventh, Eighth),
            _ => new(Third, None, Fifth, Sixth, None, None),
        };

    /// <summary>Where the channels other than left and right are in a layout, each -1 when the layout does not have it.</summary>
    /// <param name="Centre">The centre, mixed into both sides.</param>
    /// <param name="RearCentre">The rear centre, mixed into both sides.</param>
    /// <param name="LeftFirst">The first channel mixed into the left side only.</param>
    /// <param name="RightFirst">The first channel mixed into the right side only.</param>
    /// <param name="LeftSecond">The second channel mixed into the left side only.</param>
    /// <param name="RightSecond">The second channel mixed into the right side only.</param>
    private readonly record struct Places(int Centre, int RearCentre, int LeftFirst, int RightFirst, int LeftSecond, int RightSecond);
}
