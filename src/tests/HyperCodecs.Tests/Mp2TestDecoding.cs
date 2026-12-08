// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp2;

namespace HyperCodecs.Tests;

/// <summary>Decodes frames held in memory, one frame to a packet.</summary>
internal static class Mp2TestDecoding
{
    /// <summary>The seconds a packet lasts in the tests, which no decoder here reads.</summary>
    private const double PacketSeconds = 0.026;

    /// <summary>Makes the track of a layer 1 or 2 stream.</summary>
    /// <param name="sampleRate">The samples a second.</param>
    /// <param name="channels">The channels.</param>
    /// <returns>The track.</returns>
    internal static MediaTrack TrackOf(int sampleRate, int channels) =>
        new(0, MediaTrackKind.Audio, MediaCodec.Mp2, sampleRate, channels, 0, 0, 0, default);

    /// <summary>Decodes frames with a new decoder.</summary>
    /// <param name="frames">The frames, each one packet.</param>
    /// <param name="sampleRate">The samples a second of the track.</param>
    /// <param name="channels">The channels of the track.</param>
    /// <returns>The sound.</returns>
    internal static PcmBuffer Decode(IEnumerable<byte[]> frames, int sampleRate, int channels)
    {
        using var decoder = Mp2Decoder.Create(TrackOf(sampleRate, channels));
        var pcm = new PcmBuffer();
        DecodeWith(decoder, frames, pcm);
        return pcm;
    }

    /// <summary>Decodes frames with a decoder that is kept.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="frames">The frames, each one packet.</param>
    /// <param name="pcm">Receives the sound.</param>
    internal static void DecodeWith(AudioDecoder decoder, IEnumerable<byte[]> frames, PcmBuffer pcm)
    {
        var packet = new MediaPacket();
        var time = 0D;
        foreach (var frame in frames)
        {
            frame.CopyTo(packet.Begin(0, frame.Length, time, PacketSeconds, true));
            decoder.Decode(packet, pcm);
            time += PacketSeconds;
        }
    }
}
