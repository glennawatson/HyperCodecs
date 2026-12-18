// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Indexes video streams that carry one picture per packetized elementary stream packet.</summary>
internal static class MpegTsPesVideoTrack
{
    /// <summary>Builds a track from its first readable video header and indexes its pictures.</summary>
    /// <param name="input">The elementary stream and its track number.</param>
    /// <param name="codec">Whether to read H.264 or MPEG-4 Visual headers.</param>
    /// <param name="packets">Receives the packets, timed in seconds from the 90 kHz clock.</param>
    /// <param name="cancellationToken">Cancels between pictures.</param>
    /// <returns>The track, or null when no picture carries a readable video header.</returns>
    internal static MediaTrack? Build(in MpegTsTrackInput input, MediaCodec codec, ref ContainerPacketBuffer<MpegTsPacket> packets, CancellationToken cancellationToken)
    {
        var units = input.Data.Units.Items;
        MediaTrack? track = null;
        var first = packets.Count;
        var ticks = 0L;
        var clocked = false;
        for (var index = 0; index < units.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var unit = units[index];
            var end = index + 1 < units.Length ? units[index + 1].StreamOffset : input.Data.Length;
            var length = (int)Math.Min(end - unit.StreamOffset, int.MaxValue);
            if (length == 0)
            {
                continue;
            }

            var bytes = input.Elementary.Get(unit.StreamOffset, length);
            bytes = bytes[..Math.Min(length, bytes.Length)];
            track ??= ReadTrack(bytes, input.Track, codec);
            if (unit.PresentationTimestamp is { } stamp)
            {
                ticks = clocked ? MpegProgramVideoClock.Unwrap(stamp, ticks) : stamp;
                clocked = true;
            }

            var isKey = unit.RandomAccess || IsKeyPicture(bytes, codec);
            packets.Add(new(unit.StreamOffset, 0, length, input.Track, (double)ticks / MpegPacketizedElementaryStreamPayloadHeaders.ClockFrequency, 0, isKey));
        }

        if (track is null)
        {
            packets.RemoveFrom(first);
            return null;
        }

        MpegTsDurations.Fill(packets.Used[first..]);
        return track;
    }

    /// <summary>Reads codec configuration from a picture that carries it.</summary>
    /// <param name="bytes">The picture, written with start codes.</param>
    /// <param name="number">The track number.</param>
    /// <param name="codec">The indexed codec.</param>
    /// <returns>The track, or null when the header is not present.</returns>
    private static MediaTrack? ReadTrack(ReadOnlySpan<byte> bytes, int number, MediaCodec codec) => codec == MediaCodec.H264
        ? MpegTsH264Track.ReadTrack(bytes, number)
        : MpegTsMpeg4VisualTrack.ReadTrack(bytes, number);

    /// <summary>Checks whether a picture starts a new prediction chain.</summary>
    /// <param name="bytes">The picture, written with start codes.</param>
    /// <param name="codec">The indexed codec.</param>
    /// <returns>Whether decoding can start at the picture.</returns>
    private static bool IsKeyPicture(ReadOnlySpan<byte> bytes, MediaCodec codec) => codec == MediaCodec.H264
        ? MpegTsH264Track.HasInstantaneousDecoderRefreshSlice(bytes)
        : Mpeg4LayerFinder.StartsWithIntraPicture(bytes);
}
