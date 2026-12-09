// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Makes the packets of an MPEG-4 Part 2 visual stream, one picture for each PES packet.</summary>
internal static class MpegTsMpeg4VisualTrack
{
    /// <summary>Builds the track and adds its packets.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="packets">Receives the packets, with times in seconds of the 90 kHz clock.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The track, or <see langword="null"/> when no picture carries a layer header.</returns>
    /// <exception cref="InvalidDataException">A layer header is not valid.</exception>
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

            var isKey = unit.RandomAccess || Mpeg4LayerFinder.StartsWithIntraPicture(bytes);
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

    /// <summary>Makes the track from a picture's layer header.</summary>
    /// <param name="bytes">The bytes of the picture, written with start codes.</param>
    /// <param name="number">The track number.</param>
    /// <returns>The track, or <see langword="null"/> when the bytes have no layer header.</returns>
    /// <exception cref="InvalidDataException">The layer header is not valid.</exception>
    private static MediaTrack? TrackOf(ReadOnlySpan<byte> bytes, int number)
    {
        Mpeg4VideoObjectLayer? layer;
        try
        {
            layer = Mpeg4LayerFinder.Find(bytes);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidDataException("The MPEG-4 visual stream uses a tool that is not supported.", exception);
        }

        return layer is null ? null : new(number, MediaTrackKind.Video, MediaCodec.Mpeg4Visual, 0, 0, 0, layer.Width, layer.Height, bytes.ToArray());
    }
}
