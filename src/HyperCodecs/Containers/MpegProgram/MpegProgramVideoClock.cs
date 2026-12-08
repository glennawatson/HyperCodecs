// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Applies the explicit system clock to pictures, keeping inferred times for unstamped pictures.</summary>
internal static class MpegProgramVideoClock
{
    /// <summary>Aligns picture timestamps with their program clock, normalized to the first displayed picture.</summary>
    /// <param name="index">The elementary video index with its decode and display order.</param>
    /// <param name="segments">The program's video payloads in file order.</param>
    /// <param name="cancellationToken">Cancels timestamp matching.</param>
    /// <returns>The index with adjusted times and duration.</returns>
    internal static MpegVideoElementaryIndex Apply(in MpegVideoElementaryIndex index, ReadOnlySpan<MpegProgramVideoSegment> segments, CancellationToken cancellationToken)
    {
        var capacity = Math.Min(index.Packets.Count, segments.Length);
        var storage = ArrayPool<MpegProgramPresentationAnchor>.Shared.Rent(capacity);
        try
        {
            var count = CollectAnchors(index.Packets, segments, storage.AsSpan(0, capacity), cancellationToken);
            if (count == 0)
            {
                return index;
            }

            var anchors = storage.AsSpan(0, count);
            anchors.Sort(static (left, right) => left.TimelineTime.CompareTo(right.TimelineTime));
            return index with { Duration = ApplyTimes(index.Packets, anchors, cancellationToken) };
        }
        finally
        {
            ArrayPool<MpegProgramPresentationAnchor>.Shared.Return(storage);
        }
    }

    /// <summary>Extends the modulo clock near a previous timestamp without discarding B-picture reordering.</summary>
    /// <param name="timestamp">The packet's 33-bit clock value.</param>
    /// <param name="previous">The previous unwrapped clock in packet order.</param>
    /// <returns>The clock across wraparound.</returns>
    internal static long Unwrap(long timestamp, long previous)
    {
        const long Period = MpegPacketizedElementaryStreamPayloadHeaders.ClockPeriod;
        const long HalfPeriod = Period / 2;
        return previous + (((timestamp - previous + HalfPeriod) & (Period - 1)) - HalfPeriod);
    }

    /// <summary>Applies explicit presentation times and infers the rest from the elementary stream.</summary>
    /// <param name="packets">The pictures in decode order.</param>
    /// <param name="anchors">The explicit clock readings in display order.</param>
    /// <param name="cancellationToken">Cancels the timestamp update.</param>
    /// <returns>The playback duration in seconds.</returns>
    private static double ApplyTimes(List<MpegVideoFilePacket> packets, ReadOnlySpan<MpegProgramPresentationAnchor> anchors, CancellationToken cancellationToken)
    {
        var first = anchors[0];
        var duration = 0.0;
        for (var indexInDecodeOrder = 0; indexInDecodeOrder < packets.Count; indexInDecodeOrder++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = packets[indexInDecodeOrder];
            var anchor = FindAnchor(anchors, packet.Time);
            var clockOffset = (double)(anchor.ClockTicks - first.ClockTicks) / MpegPacketizedElementaryStreamPayloadHeaders.ClockFrequency;
            var time = clockOffset + (packet.Time - anchor.TimelineTime) + first.TimelineTime;
            packets[indexInDecodeOrder] = packet with { Time = time };
            duration = Math.Max(duration, time + packet.Duration);
        }

        return duration;
    }

    /// <summary>Finds the first picture start in each timestamped packetized elementary stream payload.</summary>
    /// <param name="packets">The elementary picture index in file order.</param>
    /// <param name="segments">The video payloads from the program stream.</param>
    /// <param name="anchors">Receives the explicit timestamps and the corresponding nominal times.</param>
    /// <param name="cancellationToken">Cancels timestamp matching.</param>
    /// <returns>The number of anchors added.</returns>
    private static int CollectAnchors(
        List<MpegVideoFilePacket> packets,
        ReadOnlySpan<MpegProgramVideoSegment> segments,
        Span<MpegProgramPresentationAnchor> anchors,
        CancellationToken cancellationToken)
    {
        var count = 0;
        var packetIndex = 0;
        foreach (var segment in segments)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (segment.PresentationTimestamp is not { } timestamp)
            {
                continue;
            }

            while (packetIndex < packets.Count && packets[packetIndex].PictureOffset < segment.VideoOffset)
            {
                packetIndex++;
            }

            if (packetIndex == packets.Count || packets[packetIndex].PictureOffset >= segment.VideoEnd)
            {
                continue;
            }

            var ticks = count == 0 ? timestamp : Unwrap(timestamp, anchors[count - 1].ClockTicks);
            anchors[count] = new(packets[packetIndex].Time, ticks);
            count++;
            packetIndex++;
        }

        return count;
    }

    /// <summary>Finds the last explicit clock not after a picture's nominal presentation time.</summary>
    /// <param name="anchors">Clock anchors in display order.</param>
    /// <param name="time">The unstamped picture's nominal presentation time.</param>
    /// <returns>An anchor from which the nominal frame intervals are counted.</returns>
    private static MpegProgramPresentationAnchor FindAnchor(ReadOnlySpan<MpegProgramPresentationAnchor> anchors, double time)
    {
        var first = 0;
        var end = anchors.Length;
        while (first < end)
        {
            var middle = first + ((end - first) >> 1);
            if (anchors[middle].TimelineTime <= time)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        return anchors[Math.Max(first - 1, 0)];
    }
}
