// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegProgram;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Makes the packets of an MPEG-1 or MPEG-2 video stream, one picture each, with the elementary stream reader.</summary>
internal static class MpegTsMpegVideoTrack
{
    /// <summary>Builds the track and adds its packets.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="packets">Receives the packets, with times in seconds of the 90 kHz clock.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The track, or <see langword="null"/> when the stream has no sequence header.</returns>
    /// <exception cref="InvalidDataException">The video stream is damaged.</exception>
    internal static MediaTrack? Build(in MpegTsTrackInput input, ref ContainerPacketBuffer<MpegTsPacket> packets, CancellationToken cancellationToken)
    {
        var sequenceOffset = MpegVideoElementaryContainer.FindSequenceHeader(input.Elementary, 0);
        if (sequenceOffset < 0)
        {
            return null;
        }

        var segments = input.Data.Segments.Items;
        var index = MpegVideoElementaryIndexReader.Read(input.Elementary, sequenceOffset, cancellationToken);
        index = MpegProgramVideoClock.Apply(index, segments, cancellationToken);
        var shift = ClockShift(index.Packets, segments);
        foreach (var picture in index.Packets)
        {
            packets.Add(new(picture.Offset, 0, picture.Length, input.Track, picture.Time + shift, picture.Duration, picture.IsKey));
        }

        return index.Track with { Index = input.Track };
    }

    /// <summary>
    /// Finds what to add to the elementary reader's times to put them on the stream's 90 kHz clock. The reader times the first
    /// timestamped picture from its own start, so the gap between that picture's time and its timestamp is the shift.
    /// </summary>
    /// <param name="pictures">The pictures, timed by the elementary reader.</param>
    /// <param name="segments">The stream's pieces, the first of each packetized elementary stream packet with its timestamp.</param>
    /// <returns>The shift in seconds, or 0 when no picture starts in a timestamped piece.</returns>
    private static double ClockShift(List<MpegVideoFilePacket> pictures, ReadOnlySpan<MpegProgramVideoSegment> segments)
    {
        var pictureIndex = 0;
        foreach (var segment in segments)
        {
            if (segment.PresentationTimestamp is not { } timestamp)
            {
                continue;
            }

            while (pictureIndex < pictures.Count && pictures[pictureIndex].PictureOffset < segment.VideoOffset)
            {
                pictureIndex++;
            }

            if (pictureIndex < pictures.Count && pictures[pictureIndex].PictureOffset < segment.VideoEnd)
            {
                return ((double)timestamp / MpegPacketizedElementaryStreamPayloadHeaders.ClockFrequency) - pictures[pictureIndex].Time;
            }
        }

        return 0;
    }
}
