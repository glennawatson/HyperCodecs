// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Containers.MpegProgram;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Reads a transport stream into the packets of every track it can read, in file order.</summary>
internal static class MpegTsIndexReader
{
    /// <summary>Reads the file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="source">The file's stream, which the elementary streams are read from.</param>
    /// <param name="start">The offset of the first packet.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The packets and tracks; the caller owns the pooled packet array.</returns>
    /// <exception cref="InvalidDataException">The file is not a transport stream, or holds no stream this library reads.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static MpegTsFileIndex Read(FileWindow window, Stream source, long start, CancellationToken cancellationToken) =>
        Build(MpegTsDemuxer.Read(window, start, cancellationToken), source, MpegTsStreamTypes.CodecOf, cancellationToken);

    /// <summary>Builds the tracks and packets of streams a demuxer gathered; a transport stream and a program stream both end here.</summary>
    /// <param name="streams">The streams, which this method gives back to their pools.</param>
    /// <param name="source">The file's stream, which the elementary streams are read from.</param>
    /// <param name="codecOf">Names the coding of a stream type, or <see cref="MediaCodec.Unknown"/> for a stream that is left out.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The packets and tracks; the caller owns the pooled packet array.</returns>
    /// <exception cref="InvalidDataException">The streams hold nothing this library reads.</exception>
    internal static MpegTsFileIndex Build(List<MpegTsStreamData> streams, Stream source, Func<int, MediaCodec> codecOf, CancellationToken cancellationToken)
    {
        var packets = new ContainerPacketBuffer<MpegTsPacket>();
        try
        {
            var readable = CountReadable(streams, codecOf);
            var tracks = new MediaTrack[readable];
            var segments = new ContainerPooledList<MpegProgramVideoSegment>[readable];
            var count = 0;
            foreach (var data in streams)
            {
                var codec = codecOf(data.Stream.StreamType);
                var track = IsReadable(data, codec) ?BuildTrack(source, data, codec, count, ref packets, cancellationToken) : null;
                data.Return(track is not null);
                if (track is null)
                {
                    continue;
                }

                tracks[count] = track;
                segments[count] = data.Segments;
                count++;
            }

            if (count == 0)
            {
                throw new InvalidDataException("The transport stream has no stream this library reads.");
            }

            // A stream that looked readable but was damaged leaves the arrays longer than the tracks.
            Array.Resize(ref tracks, count);
            Array.Resize(ref segments, count);
            var duration = Place(packets.Used, segments);
            return new(packets.Items, packets.Count, tracks, segments, duration);
        }
        catch
        {
            packets.Return();
            foreach (var data in streams)
            {
                data.Return(false);
            }

            throw;
        }
    }

    /// <summary>Counts the streams that may become tracks.</summary>
    /// <param name="streams">The program's streams.</param>
    /// <param name="codecOf">Names the coding of a stream type.</param>
    /// <returns>The streams of a coding this library reads that carry data.</returns>
    private static int CountReadable(List<MpegTsStreamData> streams, Func<int, MediaCodec> codecOf)
    {
        var count = 0;
        foreach (var data in streams)
        {
            count += IsReadable(data, codecOf(data.Stream.StreamType)) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Checks whether a stream may become a track: its coding is one this library reads and it carries data.</summary>
    /// <param name="data">The stream.</param>
    /// <param name="codec">The stream's coding.</param>
    /// <returns>Whether to try building a track.</returns>
    private static bool IsReadable(MpegTsStreamData data, MediaCodec codec) => codec != MediaCodec.Unknown && data.Segments.Count != 0;

    /// <summary>Builds one track from its elementary stream.</summary>
    /// <param name="source">The file's stream.</param>
    /// <param name="data">The stream's pieces.</param>
    /// <param name="codec">The stream's coding.</param>
    /// <param name="number">The track number it becomes.</param>
    /// <param name="packets">Receives the track's packets.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The track, or <see langword="null"/> when the stream cannot be read; it then adds no packets.</returns>
    private static MediaTrack? BuildTrack(Stream source, MpegTsStreamData data, MediaCodec codec, int number, ref ContainerPacketBuffer<MpegTsPacket> packets, CancellationToken cancellationToken)
    {
        var first = packets.Count;
        using var elementary = new MpegProgramVideoStream(source, data.Segments);
        var window = new FileWindow(elementary);
        try
        {
            var input = new MpegTsTrackInput(data, window, number);
            return codec switch
            {
                MediaCodec.H264 => MpegTsH264Track.Build(input, ref packets, cancellationToken),
                MediaCodec.Pcm => MpegProgramLinearPcmTrack.Build(input, ref packets, cancellationToken),
                MediaCodec.Mpeg4Visual => MpegTsMpeg4VisualTrack.Build(input, ref packets, cancellationToken),
                MediaCodec.Mpeg1Video or MediaCodec.Mpeg2Video => MpegTsMpegVideoTrack.Build(input, ref packets, cancellationToken),
                _ => MpegTsAudioTrack.Build(input, codec, ref packets, cancellationToken),
            };
        }
        catch (InvalidDataException)
        {
            // A damaged stream is left out; the program's other streams can still be read.
            packets.RemoveFrom(first);
            return null;
        }
        finally
        {
            window.Release();
        }
    }

    /// <summary>Times the packets from the earliest one, gives each its file offset and puts them in file order.</summary>
    /// <param name="packets">The packets of every track.</param>
    /// <param name="segments">For each track, its elementary stream's pieces.</param>
    /// <returns>The playing time in seconds.</returns>
    private static double Place(Span<MpegTsPacket> packets, ContainerPooledList<MpegProgramVideoSegment>[] segments)
    {
        var origin = double.MaxValue;
        foreach (var packet in packets)
        {
            origin = Math.Min(origin, packet.Time);
        }

        var duration = 0.0;
        foreach (ref var packet in packets)
        {
            var time = packet.Time - origin;
            packet = packet with { Time = time, FileOffset = MpegTsSegments.FileOffsetOf(segments[packet.Track].Items, packet.StreamOffset) };
            duration = Math.Max(duration, time + packet.Duration);
        }

        packets.Sort(static (left, right) => left.FileOffset.CompareTo(right.FileOffset));
        return duration;
    }
}
