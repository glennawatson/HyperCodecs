// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks the mixing weights of each channel layout the decoders produce, and that decoders name the layout of their four channels.</summary>
public sealed class ChannelMixerTests
{
    /// <summary>The weight of a channel shared between both sides.</summary>
    private const float Shared = 0.70710678F;

    /// <summary>The most two mixed samples may differ and still count as the same.</summary>
    private const float Tolerance = 1e-6F;

    /// <summary>The index of the third channel.</summary>
    private const int Third = 2;

    /// <summary>The index of the fourth channel.</summary>
    private const int Fourth = 3;

    /// <summary>The index of the fifth channel.</summary>
    private const int Fifth = 4;

    /// <summary>The channels of 5.1 sound.</summary>
    private const int SixChannels = 6;

    /// <summary>The channels of 6.1 sound.</summary>
    private const int SevenChannels = 7;

    /// <summary>The channels of a layout past 7.1, which has no standard order.</summary>
    private const int NineChannels = 9;

    /// <summary>The channels of 7.1 sound.</summary>
    private const int EightChannels = 8;

    /// <summary>The index of the sixth channel.</summary>
    private const int Sixth = 5;

    /// <summary>The index of the seventh channel.</summary>
    private const int Seventh = 6;

    /// <summary>The index of the eighth channel.</summary>
    private const int Eighth = 7;

    /// <summary>The channels of sound with a centre.</summary>
    private const int ThreeChannels = 3;

    /// <summary>The channels of four channel sound.</summary>
    private const int FourChannels = 4;

    /// <summary>The channels of sound with a centre and two surrounds.</summary>
    private const int FiveChannels = 5;

    /// <summary>The AAC channel configuration of centre, left, right and rear centre.</summary>
    private const int AacCentreRearCentre = 4;

    /// <summary>The AAC channel configuration of centre, left, right and two surrounds.</summary>
    private const int AacFiveChannels = 5;

    /// <summary>A different level for each channel of a frame of up to nine channels.</summary>
    private static readonly float[] Weights = [0.1F, 0.2F, 0.3F, 0.4F, 0.5F, 0.6F, 0.7F, 0.8F, 0.9F];

    /// <summary>One frame of sound with a centre: left, right, centre.</summary>
    private static readonly float[] CentreFrame = [0.1F, 0.2F, 0.4F];

    /// <summary>One frame of four channels: left, right, and two more.</summary>
    private static readonly float[] FourFrame = [0.1F, 0.2F, 0.4F, 0.8F];

    /// <summary>One frame of five channels: left, right, centre, left surround, right surround.</summary>
    private static readonly float[] FiveFrame = [0.1F, 0.2F, 0.4F, 0.8F, 0.3F];

    /// <summary>Checks that the centre is shared between both sides at -3 dB.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Mix_ThreeChannels_SharesTheCentre()
    {
        var (left, right) = MixOneFrame(CentreFrame, ThreeChannels, ChannelLayout.Standard);
        await Assert.That(left).IsEqualTo(CentreFrame[0] + (CentreFrame[Third] * Shared)).Within(Tolerance);
        await Assert.That(right).IsEqualTo(CentreFrame[1] + (CentreFrame[Third] * Shared)).Within(Tolerance);
    }

    /// <summary>Checks that four channels are left, right, rear left and rear right: no centre, each rear on its own side.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Mix_FourChannelsStandard_MixesEachRearIntoItsSide()
    {
        var (left, right) = MixOneFrame(FourFrame, FourChannels, ChannelLayout.Standard);
        await Assert.That(left).IsEqualTo(FourFrame[0] + (FourFrame[Third] * Shared)).Within(Tolerance);
        await Assert.That(right).IsEqualTo(FourFrame[1] + (FourFrame[Fourth] * Shared)).Within(Tolerance);
    }

    /// <summary>Checks that four channels of centre and rear centre share both with both sides.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Mix_FourChannelsCentreAndRearCentre_ShareBothChannels()
    {
        var (left, right) = MixOneFrame(FourFrame, FourChannels, ChannelLayout.CentreAndRearCentre);
        await Assert.That(left).IsEqualTo(FourFrame[0] + (FourFrame[Third] * Shared) + (FourFrame[Fourth] * Shared)).Within(Tolerance);
        await Assert.That(right).IsEqualTo(FourFrame[1] + (FourFrame[Third] * Shared) + (FourFrame[Fourth] * Shared)).Within(Tolerance);
    }

    /// <summary>Checks that five channels share the centre and mix each surround into its side.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Mix_FiveChannels_MixesCentreAndSurrounds()
    {
        var (left, right) = MixOneFrame(FiveFrame, FiveChannels, ChannelLayout.Standard);
        await Assert.That(left).IsEqualTo(FiveFrame[0] + (FiveFrame[Third] * Shared) + (FiveFrame[Fourth] * Shared)).Within(Tolerance);
        await Assert.That(right).IsEqualTo(FiveFrame[1] + (FiveFrame[Third] * Shared) + (FiveFrame[Fifth] * Shared)).Within(Tolerance);
    }

    /// <summary>Checks that every layout of five to eight channels mixes the centre into both sides and each other channel into its side, at -3 dB, with the low frequency channel left out.</summary>
    /// <param name="channels">The channels.</param>
    /// <param name="bothSides">The indexes mixed into both sides.</param>
    /// <param name="leftOnly">The indexes mixed into the left side.</param>
    /// <param name="rightOnly">The indexes mixed into the right side.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(SixChannels, new[] { Third }, new[] { Fifth }, new[] { Sixth })]
    [Arguments(SevenChannels, new[] { Third, Fifth }, new[] { Sixth }, new[] { Seventh })]
    [Arguments(EightChannels, new[] { Third }, new[] { Fifth, Seventh }, new[] { Sixth, Eighth })]
    [Arguments(NineChannels, new[] { Third }, new[] { Fifth }, new[] { Sixth })]
    public async Task Mix_WaveOrderLayouts_FollowTheDownmixWeights(int channels, int[] bothSides, int[] leftOnly, int[] rightOnly)
    {
        var frame = new float[channels];
        for (var index = 0; index < channels; index++)
        {
            frame[index] = Weights[index];
        }

        var expectedLeft = frame[0];
        var expectedRight = frame[1];
        foreach (var index in bothSides)
        {
            expectedLeft += frame[index] * Shared;
            expectedRight += frame[index] * Shared;
        }

        foreach (var index in leftOnly)
        {
            expectedLeft += frame[index] * Shared;
        }

        foreach (var index in rightOnly)
        {
            expectedRight += frame[index] * Shared;
        }

        var (left, right) = MixOneFrame(frame, channels, ChannelLayout.Standard);
        await Assert.That(left).IsEqualTo(expectedLeft).Within(Tolerance);
        await Assert.That(right).IsEqualTo(expectedRight).Within(Tolerance);
    }

    /// <summary>Checks that AAC channel configuration 4 names its centre and rear centre layout and other configurations stay standard.</summary>
    /// <param name="configuration">The AAC channel configuration.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="expected">The layout the decoder reports.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(AacCentreRearCentre, FourChannels, ChannelLayout.CentreAndRearCentre)]
    [Arguments(AacFiveChannels, FiveChannels, ChannelLayout.Standard)]
    public async Task Layout_AacDecoder_NamesTheConfigurationLayout(int configuration, int channels, ChannelLayout expected)
    {
        using var decoder = AacDecoding.Create(AacFrames.Configuration(AacDecoding.Rate44100, configuration, 0), channels);
        await Assert.That(decoder.Layout).IsEqualTo(expected);
    }

    /// <summary>Checks that a Vorbis stream of four channels, which are front and rear pairs, is mixed as the standard layout.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Layout_VorbisQuad_IsStandard()
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "vorbis-quad.ogg")));
        using var decoder = Required.Value(AudioDecoders.Create(container.Tracks[0]));
        await Assert.That(decoder.Channels).IsEqualTo(FourChannels);
        await Assert.That(decoder.Layout).IsEqualTo(ChannelLayout.Standard);
    }

    /// <summary>Mixes one frame.</summary>
    /// <param name="frame">The samples.</param>
    /// <param name="channels">The channels.</param>
    /// <param name="layout">The layout.</param>
    /// <returns>The left and right samples.</returns>
    private static (float Left, float Right) MixOneFrame(float[] frame, int channels, ChannelLayout layout)
    {
        var left = new float[1];
        var right = new float[1];
        ChannelMixer.Mix(frame, channels, layout, left, right);
        return (left[0], right[0]);
    }
}
