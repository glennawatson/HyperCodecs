// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>What a test needs to know about one packet a container gave.</summary>
/// <param name="Track">The track the packet belongs to.</param>
/// <param name="Time">The presentation time in seconds.</param>
/// <param name="Size">The bytes of the packet.</param>
/// <param name="IsKey">Whether decoding can start at the packet.</param>
internal readonly record struct Mp4TestPacket(int Track, double Time, int Size, bool IsKey)
{
    /// <summary>Opens a file and reads every packet.</summary>
    /// <param name="file">The file bytes.</param>
    /// <returns>The packets in file order.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    internal static List<Mp4TestPacket> ReadAll(byte[] file)
    {
        using var container = MediaContainers.Open(new MemoryStream(file)) ?? throw new InvalidDataException("The test file did not open.");
        List<Mp4TestPacket> packets = [];
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            packets.Add(new(packet.Track, packet.Time, packet.Data.Length, packet.IsKey));
        }

        return packets;
    }
}
