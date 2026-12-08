// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Reads the coded pictures of the MPEG video fixtures.</summary>
internal static class MpegVideoTestPackets
{
    /// <summary>Reads the video packets of a fixture file.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <param name="track">The video track.</param>
    /// <returns>The packets.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    internal static List<byte[]> Read(string name, out MediaTrack track)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)) ?? throw new InvalidDataException($"{name} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        track = container.Tracks[index];
        List<byte[]> clip = [];
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == index)
            {
                clip.Add(packet.Data.ToArray());
            }
        }

        return clip;
    }

    /// <summary>Joins the packets of a fixture into one elementary stream.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>The elementary stream bytes.</returns>
    internal static byte[] ElementaryStream(string name) => [.. Read(name, out _).SelectMany(static packet => packet)];
}
