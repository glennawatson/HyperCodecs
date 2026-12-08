// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;
using HyperCodecs.Mp3;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>
/// Makes the packets of an AAC or MPEG audio stream, one frame each, from the frame headers. The layer of MPEG audio comes from its
/// first frame: layer 3 is an MP3 track and layers 1 and 2 are an MP2 track. Frames of another layer are passed over.
/// </summary>
internal static class MpegTsAudioTrack
{
    /// <summary>The samples of every AAC frame.</summary>
    private const int AacFrameSamples = 1_024;

    /// <summary>The bytes read to find a frame header: enough for an audio data transport stream header, which is longer than an MPEG audio one.</summary>
    private const int HeaderBytes = AdtsHeader.BaseSize;

    /// <summary>Builds the track and adds its packets.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="codec">The stream's coding: <see cref="MediaCodec.Aac"/>, or <see cref="MediaCodec.Mp3"/> for MPEG audio of any layer.</param>
    /// <param name="packets">Receives the packets, with times in seconds of the 90 kHz clock.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The track, or <see langword="null"/> when no frame is found. MPEG audio of layer 1 or 2 gives a track coded <see cref="MediaCodec.Mp2"/>.</returns>
    internal static MediaTrack? Build(in MpegTsTrackInput input, MediaCodec codec, ref ContainerPacketBuffer<MpegTsPacket> packets, CancellationToken cancellationToken)
    {
        var data = input.Data;
        MediaTrack? track = null;
        var time = StartTime(data.Units.Items);
        var offset = 0L;
        while (offset < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = input.Elementary.Get(offset, HeaderBytes);
            if (!TryFrame(codec, bytes, track is null, out var frame, out var configuration) || !Fits(frame, track, data.Length - offset))
            {
                // Damaged bytes are passed over to the next packetized elementary stream packet, where a frame starts again.
                offset = NextUnitStart(data.Units.Items, offset);
                continue;
            }

            track ??= new(input.Track, MediaTrackKind.Audio, frame.Codec, frame.SampleRate, frame.Channels, 0, 0, 0, configuration);
            var duration = (double)frame.Samples / frame.SampleRate;
            packets.Add(new(offset + frame.HeaderLength, 0, frame.Length - frame.HeaderLength, input.Track, time, duration, true));
            time += duration;
            offset += frame.Length;
        }

        return track;
    }

    /// <summary>Gets the coding of an MPEG audio layer.</summary>
    /// <param name="layer">The layer, 1 to 3.</param>
    /// <returns><see cref="MediaCodec.Mp3"/> for layer 3, <see cref="MediaCodec.Mp2"/> for layers 1 and 2.</returns>
    internal static MediaCodec CodecOfLayer(int layer) => layer == Mp3FrameHeader.Layer3 ? MediaCodec.Mp3 : MediaCodec.Mp2;

    /// <summary>Checks that a frame lies in the stream and has the coding of the track's first frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="track">The track so far, or <see langword="null"/> before the first frame.</param>
    /// <param name="remaining">The stream's bytes from the frame's start.</param>
    /// <returns>Whether the frame is a packet of the track.</returns>
    private static bool Fits(in MpegTsAudioFrame frame, MediaTrack? track, long remaining) =>
        frame.Length <= remaining && (track is null || track.Codec == frame.Codec);

    /// <summary>Reads a frame header.</summary>
    /// <param name="codec">The coding.</param>
    /// <param name="bytes">The bytes at the frame's start.</param>
    /// <param name="wantsConfiguration">Whether to make the decoder configuration, which only the first frame gives the track.</param>
    /// <param name="frame">Receives the frame's size and timing.</param>
    /// <param name="configuration">Receives the decoder configuration the header gives: the AAC audio specific config, or nothing for MPEG audio.</param>
    /// <returns>Whether a usable frame header was found.</returns>
    private static bool TryFrame(MediaCodec codec, ReadOnlySpan<byte> bytes, bool wantsConfiguration, out MpegTsAudioFrame frame, out ReadOnlyMemory<byte> configuration)
    {
        frame = default;
        configuration = default;
        if (codec == MediaCodec.Mp3)
        {
            if (!Mp3FrameHeader.TryParse(bytes, out var mpeg))
            {
                return false;
            }

            frame = new(0, mpeg.FrameLength, mpeg.SamplesPerFrame, mpeg.SampleRate, mpeg.Channels, CodecOfLayer(mpeg.Layer));
            return true;
        }

        var rates = AacBands.SampleRates;
        if (!AdtsHeader.TryRead(bytes, out var header) || header.RateIndex >= rates.Length || header.Channels == 0 || header.FrameLength <= header.HeaderLength)
        {
            return false;
        }

        frame = new(header.HeaderLength, header.FrameLength, AacFrameSamples, rates[header.RateIndex], header.Channels, MediaCodec.Aac);
        configuration = wantsConfiguration ? AdtsContainer.BuildConfiguration(header) : default;
        return true;
    }

    /// <summary>Finds the time of the stream's first packetized elementary stream packet with a timestamp.</summary>
    /// <param name="units">The packetized elementary stream packet starts.</param>
    /// <returns>The time in seconds, or 0 when no packet has a timestamp.</returns>
    private static double StartTime(ReadOnlySpan<MpegTsUnit> units)
    {
        foreach (var unit in units)
        {
            if (unit.PresentationTimestamp is { } timestamp)
            {
                return (double)timestamp / MpegPacketizedElementaryStreamPayloadHeaders.ClockFrequency;
            }
        }

        return 0;
    }

    /// <summary>Finds the next packetized elementary stream packet start after an offset.</summary>
    /// <param name="units">The packetized elementary stream packet starts.</param>
    /// <param name="offset">The offset.</param>
    /// <returns>The start, or <see cref="long.MaxValue"/> when no packet starts after the offset.</returns>
    private static long NextUnitStart(ReadOnlySpan<MpegTsUnit> units, long offset)
    {
        var first = 0;
        var end = units.Length;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (units[middle].StreamOffset <= offset)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return first < units.Length ? units[first].StreamOffset : long.MaxValue;
    }
}
