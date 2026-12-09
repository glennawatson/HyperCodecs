// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Decodes hand-written AAC frames.</summary>
internal static class AacDecoding
{
    /// <summary>The sample rate index of 44.1 kHz.</summary>
    internal const int Rate44100 = 4;

    /// <summary>The samples of an AAC frame.</summary>
    internal const int FrameSamples = 1024;

    /// <summary>The rate of 44.1 kHz.</summary>
    private const int Hertz = 44_100;

    /// <summary>Makes a decoder.</summary>
    /// <param name="configuration">The track's configuration bytes.</param>
    /// <param name="channels">The channels the track says.</param>
    /// <returns>The decoder.</returns>
    internal static AudioDecoder Create(byte[] configuration, int channels) =>
        Required.Value(AudioDecoders.Create(Track(configuration, channels)));

    /// <summary>Makes an AAC track.</summary>
    /// <param name="configuration">The track's configuration bytes.</param>
    /// <param name="channels">The channels the track says.</param>
    /// <returns>The track.</returns>
    internal static MediaTrack Track(byte[] configuration, int channels) => new(0, MediaTrackKind.Audio, MediaCodec.Aac, Hertz, channels, 0, 0, 0, configuration);

    /// <summary>Decodes frames with a new decoder of 44.1 kHz.</summary>
    /// <param name="channelConfiguration">The channel configuration of the config.</param>
    /// <param name="channels">The channels the track says.</param>
    /// <param name="frames">The frames.</param>
    /// <returns>The sound.</returns>
    internal static PcmBuffer Decode(int channelConfiguration, int channels, params byte[][] frames) =>
        Decode(AacFrames.Configuration(Rate44100, channelConfiguration, 0), channels, frames);

    /// <summary>Decodes frames with a new decoder.</summary>
    /// <param name="configuration">The track's configuration bytes.</param>
    /// <param name="channels">The channels the track says.</param>
    /// <param name="frames">The frames.</param>
    /// <returns>The sound.</returns>
    internal static PcmBuffer Decode(byte[] configuration, int channels, params byte[][] frames)
    {
        using var decoder = Create(configuration, channels);
        var output = new PcmBuffer();
        var packet = new MediaPacket();
        foreach (var frame in frames)
        {
            frame.CopyTo(packet.Begin(0, frame.Length, 0, 0, true));
            decoder.Decode(packet, output);
        }

        return output;
    }

    /// <summary>Tells whether any sample is not zero.</summary>
    /// <param name="sound">The sound.</param>
    /// <returns>Whether any sample is not zero.</returns>
    internal static bool HasSound(PcmBuffer sound)
    {
        foreach (var sample in sound.Samples)
        {
            if (sample != 0F)
            {
                return true;
            }
        }

        return false;
    }
}
