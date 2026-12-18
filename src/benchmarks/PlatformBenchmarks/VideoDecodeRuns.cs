// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>Reads the coded pictures of a fixture and decodes them, for the benchmarks of each system's decoder.</summary>
internal static class VideoDecodeRuns
{
    /// <summary>Reads the video track of a fixture.</summary>
    /// <param name="source">The fixture's file name.</param>
    /// <param name="packets">Receives the coded pictures.</param>
    /// <returns>The track.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    internal static MediaTrack Read(string source, List<MediaPacket> packets)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", source);
        using var container = MediaContainers.Open(path) ?? throw new InvalidDataException($"{source} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var track = container.Tracks[index];
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            var copy = new MediaPacket();
            packet.Data.CopyTo(copy.Begin(packet.Track, packet.Length, packet.Time, packet.Duration, packet.IsKey));
            packets.Add(copy);
        }

        return track;
    }

    /// <summary>Decodes every picture, handing each back as a player does once it has shown it.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packets">The coded pictures.</param>
    /// <param name="frames">The list the decoded pictures pass through.</param>
    /// <returns>The number of pictures.</returns>
    internal static int DecodeAll(VideoDecoder decoder, List<MediaPacket> packets, List<VideoFrame> frames)
    {
        decoder.Reset();
        var count = 0;
        foreach (var packet in packets)
        {
            decoder.Decode(packet, frames);
            count += Recycle(decoder, frames);
        }

        decoder.Flush(frames);
        return count + Recycle(decoder, frames);
    }

    /// <summary>Hands the pictures back to the decoder.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="frames">The pictures.</param>
    /// <returns>The number of pictures.</returns>
    private static int Recycle(VideoDecoder decoder, List<VideoFrame> frames)
    {
        var count = frames.Count;
        foreach (var frame in frames)
        {
            decoder.Recycle(frame);
        }

        frames.Clear();
        return count;
    }
}
