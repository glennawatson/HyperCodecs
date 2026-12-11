// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>Loads video samples and decodes them with the benchmark's buffers.</summary>
internal static class VideoBenchmarkRuns
{
    /// <summary>Reads independent copies of the video packets in a fixture.</summary>
    /// <param name="name">The fixture's file name.</param>
    /// <param name="track">Receives the video track.</param>
    /// <returns>The packets in decode order.</returns>
    internal static MediaPacket[] ReadPictures(string name, out MediaTrack track)
    {
        using var container = ContainerBenchmarkRuns.Open(ContainerBenchmarkRuns.FixturePath(name), name);
        var index = container.FindTrack(MediaTrackKind.Video);
        track = container.Tracks[index];
        var pictures = new List<MediaPacket>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            var copy = new MediaPacket();
            packet.Data.CopyTo(copy.Begin(packet.Track, packet.Length, packet.Time, packet.Duration, packet.IsKey));
            pictures.Add(copy);
        }

        return [.. pictures];
    }

    /// <summary>Decodes a packet that produces exactly one displayed frame and recycles it.</summary>
    /// <param name="decoder">The warmed decoder.</param>
    /// <param name="packet">The next packet in decode order.</param>
    /// <param name="output">The empty, reusable output list.</param>
    internal static void DecodeSingle(VideoDecoder decoder, MediaPacket packet, List<VideoFrame> output)
    {
        decoder.Decode(packet, output);
        decoder.Recycle(output[0]);
        output.Clear();
    }

    /// <summary>Decodes from the first packet and returns each frame to the decoder.</summary>
    /// <param name="decoder">The decoder owned by the benchmark.</param>
    /// <param name="pictures">The packets in decode order.</param>
    /// <param name="output">The empty, reusable output list.</param>
    /// <returns>The number of decoded pictures.</returns>
    internal static int DecodeAll(VideoDecoder decoder, MediaPacket[] pictures, List<VideoFrame> output)
    {
        decoder.Reset();
        var count = 0;
        foreach (var picture in pictures)
        {
            decoder.Decode(picture, output);
            count += output.Count;
            foreach (var frame in output)
            {
                decoder.Recycle(frame);
            }

            output.Clear();
        }

        return count;
    }
}
