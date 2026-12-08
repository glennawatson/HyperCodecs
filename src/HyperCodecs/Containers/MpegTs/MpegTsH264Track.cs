// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.H264;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Makes the packets of an H.264 stream, one access unit for each packetized elementary stream packet as ISO/IEC 13818-1, 2.14 has writers align them.</summary>
internal static class MpegTsH264Track
{
    /// <summary>Builds the track and adds its packets.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="packets">Receives the packets, with times in seconds of the 90 kHz clock.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The track, or <see langword="null"/> when no access unit carries a sequence parameter set.</returns>
    internal static MediaTrack? Build(in MpegTsTrackInput input, ref ContainerPacketBuffer<MpegTsPacket> packets, CancellationToken cancellationToken)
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
            track ??= TrackOf(bytes, input.Track);
            if (unit.PresentationTimestamp is { } stamp)
            {
                ticks = clocked ? MpegProgramVideoClock.Unwrap(stamp, ticks) : stamp;
                clocked = true;
            }

            var isKey = unit.RandomAccess || HasInstantaneousDecoderRefreshSlice(bytes);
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

    /// <summary>Makes the track from an access unit's parameter sets.</summary>
    /// <param name="accessUnit">The access unit.</param>
    /// <param name="number">The track number.</param>
    /// <returns>The track, or <see langword="null"/> when the access unit has no readable sequence parameter set.</returns>
    private static MediaTrack? TrackOf(ReadOnlySpan<byte> accessUnit, int number)
    {
        var configuration = H264ByteStreamConfiguration.From(accessUnit);
        return H264ByteStreamConfiguration.SizeOf(configuration) is { } size
            ? new(number, MediaTrackKind.Video, MediaCodec.H264, 0, 0, 0, size.Width, size.Height, configuration)
            : null;
    }

    /// <summary>Checks whether an access unit holds an instantaneous decoding refresh slice, from which decoding can start.</summary>
    /// <param name="accessUnit">The access unit, written with start codes.</param>
    /// <returns>Whether a slice of the access unit is an instantaneous decoder refresh slice.</returns>
    private static bool HasInstantaneousDecoderRefreshSlice(ReadOnlySpan<byte> accessUnit)
    {
        var position = 0;
        while (NetworkAbstractionLayerUnits.TryNextInByteStream(accessUnit, ref position, out var networkAbstractionLayer))
        {
            if (H264NetworkAbstractionLayer.TypeOf(accessUnit[networkAbstractionLayer.Offset]) == H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice)
            {
                return true;
            }
        }

        return false;
    }
}
