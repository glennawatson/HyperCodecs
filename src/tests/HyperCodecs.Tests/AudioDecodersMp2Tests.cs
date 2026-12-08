// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp2;

namespace HyperCodecs.Tests;

/// <summary>Checks which decoder the audio decoder factory gives a track.</summary>
public sealed class AudioDecodersMp2Tests
{
    /// <summary>The samples a second of the tracks.</summary>
    private const int SampleRate = 44_100;

    /// <summary>The channels of the tracks.</summary>
    private const int Channels = 2;

    /// <summary>Checks that an MP2 track gets the layer 1 and 2 decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_Mp2Track_GivesTheLayerOneAndTwoDecoder()
    {
        using var decoder = AudioDecoders.Create(Mp2TestDecoding.TrackOf(SampleRate, Channels));

        await Assert.That(decoder).IsTypeOf<Mp2Decoder>();
    }

    /// <summary>Checks that a track that is not sound, or whose codec has no decoder, gets none.</summary>
    /// <param name="kind">The kind of the track.</param>
    /// <param name="codec">The codec of the track.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaTrackKind.Video, MediaCodec.Mp2)]
    [Arguments(MediaTrackKind.Audio, MediaCodec.Unknown)]
    public async Task Create_NotSoundOrNoDecoder_GivesNone(MediaTrackKind kind, MediaCodec codec)
    {
        var track = new MediaTrack(0, kind, codec, SampleRate, Channels, 0, 0, 0, default);

        await Assert.That(AudioDecoders.Create(track)).IsNull();
    }
}
