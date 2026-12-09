// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Opens and reads synthetic ASF files for tests.</summary>
internal static class AsfTestReads
{
    /// <summary>Opens a file held in memory.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <returns>The container, which owns the stream.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    internal static MediaContainer Open(byte[] file) => TryOpen(file) ?? throw new InvalidDataException("The ASF file did not open.");

    /// <summary>Opens a file held in memory, or gives <see langword="null"/> when no container reads it.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <returns>The container, which owns the stream, or <see langword="null"/>.</returns>
    internal static MediaContainer? TryOpen(byte[] file) => MediaContainers.Open(new MemoryStream(file));

    /// <summary>Opens a file held in memory and reads every packet.</summary>
    /// <param name="file">The file's bytes.</param>
    /// <returns>The packets in the order the container gives them.</returns>
    internal static List<AsfTestRead> ReadAll(byte[] file)
    {
        using var container = Open(file);
        return ReadAll(container);
    }

    /// <summary>Reads every packet a container has left.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The packets in the order the container gives them.</returns>
    internal static List<AsfTestRead> ReadAll(MediaContainer container)
    {
        var reads = new List<AsfTestRead>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            reads.Add(new(packet.Track, packet.Time, packet.Duration, packet.IsKey, packet.Data.ToArray()));
        }

        return reads;
    }

    /// <summary>Makes bytes that differ by position and seed, so a packet read from the wrong place does not match.</summary>
    /// <param name="length">The number of bytes.</param>
    /// <param name="seed">A number that changes the bytes.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        for (var index = 0; index < length; index++)
        {
            bytes[index] = (byte)(index + seed);
        }

        return bytes;
    }
}
