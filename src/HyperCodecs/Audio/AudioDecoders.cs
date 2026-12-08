// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;
using HyperCodecs.Audio;
using HyperCodecs.Flac;
using HyperCodecs.Mp2;
using HyperCodecs.Mp3;
using HyperCodecs.Opus;
using HyperCodecs.Vorbis;

namespace HyperCodecs;

/// <summary>Makes the decoder for a sound track.</summary>
public static class AudioDecoders
{
    /// <summary>Makes a decoder.</summary>
    /// <param name="track">The sound track.</param>
    /// <returns>The decoder, or <see langword="null"/> when this library does not decode the track's coding.</returns>
    public static AudioDecoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Kind != MediaTrackKind.Audio)
        {
            return null;
        }

        try
        {
            return track.Codec switch
            {
                MediaCodec.Pcm or MediaCodec.PcmFloat or MediaCodec.ALaw or MediaCodec.MuLaw => new PcmDecoder(track),
                MediaCodec.Flac => FlacDecoder.Create(track),
                MediaCodec.Mp2 => Mp2Decoder.Create(track),
                MediaCodec.Mp3 => Mp3Decoder.Create(track),
                MediaCodec.Vorbis => VorbisDecoder.Create(track),
                MediaCodec.Opus => OpusDecoder.Create(track),
                MediaCodec.Aac => AacDecoder.Create(track),
                _ => null,
            };
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
