// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.H264;

namespace HyperCodecs.Containers.Avi;

/// <summary>Reads the headers and data chunks of an AVI file, including OpenDML files of several RIFF segments.</summary>
/// <remarks>
/// The data chunks are found by walking the "movi" lists rather than by trusting an index, so files whose index is missing,
/// partial or wrong still play. The indexes are read afterwards only for their key frame flags.
/// </remarks>
internal static class AviIndexReader
{
    /// <summary>Reads an AVI file.</summary>
    /// <param name="window">The file.</param>
    /// <param name="start">The offset of the file's first byte.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    /// <returns>The packets and tracks; the caller owns the packet array.</returns>
    /// <exception cref="InvalidDataException">The file is not AVI or has no video or sound stream.</exception>
    internal static AviFileIndex Read(FileWindow window, long start, CancellationToken cancellationToken)
    {
        if (AviChunk.Read(window, start, window.Length) is not { Identifier: AviChunkIdentifiers.Riff } first || first.ListType(window) != AviChunkIdentifiers.Avi)
        {
            throw new InvalidDataException("The file is not AVI.");
        }

        var table = ArrayPool<AviStream>.Shared.Rent(AviHeaderReader.MostStreams);
        try
        {
            ReadOnlySpan<AviStream> streams = table.AsSpan(0, FindStreams(window, first, table.AsSpan(0, AviHeaderReader.MostStreams)));
            var tracks = TracksOf(streams);
            Span<int> chunks = stackalloc int[AviHeaderReader.MostStreams];
            Span<double> units = stackalloc double[AviHeaderReader.MostStreams];
            var clocks = new AviStreamClocks(streams, chunks, units);
            var packets = ScanSegments(window, first, ref clocks, streams, cancellationToken);
            ConfigureByteStreamTracks(window, tracks, packets.Used);
            return new(packets.Items, packets.Count, tracks, clocks.End);
        }
        finally
        {
            ArrayPool<AviStream>.Shared.Return(table, true);
        }
    }

    /// <summary>Scans the data of every segment and marks the key frames.</summary>
    /// <param name="window">The file.</param>
    /// <param name="first">The first segment.</param>
    /// <param name="clocks">The stream clocks.</param>
    /// <param name="streams">The streams by stream number.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    /// <returns>The packets, in a pooled array the caller owns.</returns>
    private static ContainerPacketBuffer<AviPacket> ScanSegments(FileWindow window, AviChunk first, ref AviStreamClocks clocks, ReadOnlySpan<AviStream> streams, CancellationToken cancellationToken)
    {
        var packets = new ContainerPacketBuffer<AviPacket>();
        var indexes = new ContainerPacketBuffer<AviChunk>();
        try
        {
            AviChunk? legacy = null;
            for (AviChunk? segment = first; segment is { } current; segment = NextSegment(window, current))
            {
                var found = ScanSegment(window, current, ref clocks, ref packets, ref indexes, cancellationToken);
                legacy ??= found;
            }

            AviKeyFrames.Mark(window, indexes.Used, legacy, streams, packets.Used);
            return packets;
        }
        catch
        {
            packets.Return();
            throw;
        }
        finally
        {
            indexes.Return();
        }
    }

    /// <summary>
    /// Gives each H.264 track that has no configuration the parameter sets of its first packet. AVI writers store H.264 as a byte
    /// stream with start codes and the parameter sets in the stream, so the format has no decoder configuration record.
    /// </summary>
    /// <param name="window">The file.</param>
    /// <param name="tracks">The tracks, updated in place.</param>
    /// <param name="packets">The packets in file order.</param>
    private static void ConfigureByteStreamTracks(FileWindow window, MediaTrack[] tracks, ReadOnlySpan<AviPacket> packets)
    {
        for (var index = 0; index < tracks.Length; index++)
        {
            if (tracks[index] is not { Codec: MediaCodec.H264, Configuration.IsEmpty: true } track || FirstPacketOf(packets, index) is not { } packet)
            {
                continue;
            }

            var data = window.Get(packet.Offset, packet.Length);
            tracks[index] = track with { Configuration = H264ByteStreamConfiguration.From(data[..Math.Min(packet.Length, data.Length)]) };
        }
    }

    /// <summary>Finds a track's first packet.</summary>
    /// <param name="packets">The packets in file order.</param>
    /// <param name="track">The track.</param>
    /// <returns>The packet, or <see langword="null"/> when the track has none.</returns>
    private static AviPacket? FirstPacketOf(ReadOnlySpan<AviPacket> packets, int track)
    {
        foreach (var packet in packets)
        {
            if (packet.Track == track)
            {
                return packet;
            }
        }

        return null;
    }

    /// <summary>Gathers the tracks of the exposed streams.</summary>
    /// <param name="streams">The streams by stream number.</param>
    /// <returns>The tracks, in stream order.</returns>
    /// <exception cref="InvalidDataException">No stream is exposed.</exception>
    private static MediaTrack[] TracksOf(ReadOnlySpan<AviStream> streams)
    {
        var count = 0;
        foreach (var stream in streams)
        {
            count += stream.Track is null ? 0 : 1;
        }

        if (count == 0)
        {
            throw new InvalidDataException("The AVI file has no video or sound stream this library reads.");
        }

        var tracks = new MediaTrack[count];
        foreach (var stream in streams)
        {
            if (stream.Track is { } track)
            {
                tracks[track.Index] = track;
            }
        }

        return tracks;
    }

    /// <summary>Gets the offset a segment ends at.</summary>
    /// <param name="window">The file.</param>
    /// <param name="segment">The segment's RIFF chunk.</param>
    /// <returns>The end, which is the end of the file when the segment's length is zero or runs past it.</returns>
    private static long SegmentEnd(FileWindow window, AviChunk segment) =>
        segment.Length == 0 ? window.Length : Math.Min(segment.Data + segment.Length, window.Length);

    /// <summary>Finds the OpenDML segment after a segment.</summary>
    /// <param name="window">The file.</param>
    /// <param name="segment">The segment.</param>
    /// <returns>The next "AVIX" segment, or <see langword="null"/>.</returns>
    private static AviChunk? NextSegment(FileWindow window, AviChunk segment) =>
        segment.Length != 0 && AviChunk.Read(window, segment.Next, window.Length) is { Identifier: AviChunkIdentifiers.Riff } next && next.ListType(window) == AviChunkIdentifiers.AviExtension
            ? next
            : null;

    /// <summary>Reads the streams of the first segment's header list.</summary>
    /// <param name="window">The file.</param>
    /// <param name="first">The first segment.</param>
    /// <param name="streams">Receives the streams by stream number.</param>
    /// <returns>The number of streams; zero when the segment has no header list.</returns>
    private static int FindStreams(FileWindow window, AviChunk first, Span<AviStream> streams)
    {
        var end = SegmentEnd(window, first);
        for (var chunk = AviChunk.Read(window, first.Data + sizeof(uint), end); chunk is { } current; chunk = AviChunk.Read(window, current.Next, end))
        {
            if (current.ListType(window) == AviChunkIdentifiers.HeaderList)
            {
                return AviHeaderReader.Read(window, current, end, streams);
            }
        }

        return 0;
    }

    /// <summary>Scans one segment's data lists.</summary>
    /// <param name="window">The file.</param>
    /// <param name="segment">The segment.</param>
    /// <param name="clocks">The stream clocks.</param>
    /// <param name="packets">Receives the packets.</param>
    /// <param name="indexes">Receives the OpenDML standard index chunks.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    /// <returns>The segment's original index chunk, or <see langword="null"/>.</returns>
    private static AviChunk? ScanSegment(
        FileWindow window,
        AviChunk segment,
        ref AviStreamClocks clocks,
        ref ContainerPacketBuffer<AviPacket> packets,
        ref ContainerPacketBuffer<AviChunk> indexes,
        CancellationToken cancellationToken)
    {
        var end = SegmentEnd(window, segment);
        AviChunk? legacy = null;
        for (var chunk = AviChunk.Read(window, segment.Data + sizeof(uint), end); chunk is { } current; chunk = AviChunk.Read(window, current.Next, end))
        {
            if (current.ListType(window) == AviChunkIdentifiers.Movie)
            {
                ScanMovie(window, current.Data + sizeof(uint), Math.Min(current.Data + current.Length, end), ref clocks, ref packets, ref indexes, cancellationToken);
            }
            else if (current.Identifier == AviChunkIdentifiers.LegacyIndex)
            {
                legacy ??= current;
            }
        }

        return legacy;
    }

    /// <summary>Scans a data list, stepping into the "rec " lists that group chunks.</summary>
    /// <param name="window">The file.</param>
    /// <param name="offset">The offset of the list's first chunk.</param>
    /// <param name="end">The offset the list ends at.</param>
    /// <param name="clocks">The stream clocks.</param>
    /// <param name="packets">Receives the packets.</param>
    /// <param name="indexes">Receives the OpenDML standard index chunks.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    private static void ScanMovie(
        FileWindow window,
        long offset,
        long end,
        ref AviStreamClocks clocks,
        ref ContainerPacketBuffer<AviPacket> packets,
        ref ContainerPacketBuffer<AviChunk> indexes,
        CancellationToken cancellationToken)
    {
        while (AviChunk.Read(window, offset, end) is { } chunk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (chunk.Identifier == AviChunkIdentifiers.List && chunk.Length >= sizeof(uint))
            {
                offset = chunk.Data + sizeof(uint);
                continue;
            }

            // A chunk cut off by the end of the list or file is where a damaged or unfinished file stops.
            if (chunk.Length > int.MaxValue || chunk.Data + chunk.Length > end)
            {
                return;
            }

            var number = AviChunkIdentifiers.DataStreamOf(chunk.Identifier);
            if (number >= 0 && clocks.Count(number, chunk.Data, (int)chunk.Length) is { } packet)
            {
                packets.Add(packet);
            }
            else if (AviChunkIdentifiers.IndexStreamOf(chunk.Identifier) >= 0)
            {
                indexes.Add(chunk);
            }

            offset = chunk.Next;
        }
    }
}
