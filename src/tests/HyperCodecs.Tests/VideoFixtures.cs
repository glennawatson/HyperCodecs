// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace HyperCodecs.Tests;

/// <summary>Decodes video fixtures and checks their pictures against lists of frame hashes.</summary>
internal static class VideoFixtures
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>Decodes a fixture and checks every picture against the hash list of the same name.</summary>
    /// <param name="name">The name of the fixture and of its hash list, without the extension.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    internal static Task AssertPicturesMatchAsync(string name) => AssertPicturesMatchAsync(name, ".mp4");

    /// <summary>Decodes a fixture with a given extension and checks every picture against the hash list of the same name.</summary>
    /// <param name="name">The name of the fixture and of its hash list, without the extension.</param>
    /// <param name="extension">The fixture's extension, including the dot.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    internal static async Task AssertPicturesMatchAsync(string name, string extension)
    {
        var frames = Decode(name + extension);
        var expected = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.sha256"));

        await Assert.That(frames.Count).IsEqualTo(expected.Length);
        for (var n = 0; n < frames.Count; n++)
        {
            await Assert.That(HashOf(frames[n])).IsEqualTo(expected[n]);
        }
    }

    /// <summary>Decodes a fixture handing every picture back to the decoder as soon as it is hashed, and checks the hashes against the hash list of the same name.</summary>
    /// <param name="name">The name of the fixture and of its hash list, without the extension.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    /// <exception cref="NotSupportedException">No decoder handles the track.</exception>
    internal static Task AssertRecycledPicturesMatchAsync(string name) => AssertRecycledPicturesMatchAsync(name, 1);

    /// <summary>Decodes a fixture with a number of threads, handing every picture back as soon as it is hashed, and checks the hashes against the hash list of the same name.</summary>
    /// <param name="name">The name of the fixture and of its hash list, without the extension.</param>
    /// <param name="threads">The most threads the decoder may use.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    /// <exception cref="NotSupportedException">No decoder handles the track.</exception>
    internal static async Task AssertRecycledPicturesMatchAsync(string name, int threads)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.mp4")) ?? throw new InvalidDataException($"{name} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        using var decoder = VideoDecoders.Create(container.Tracks[index]) ?? throw new NotSupportedException($"No decoder for {name}.");
        decoder.MaximumThreads = threads;
        var hashes = new List<string>();
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            decoder.Decode(packet, frames);
            HashAndRecycle(decoder, frames, hashes);
        }

        decoder.Flush(frames);
        HashAndRecycle(decoder, frames, hashes);
        var expected = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, FixtureFolder, $"{name}.sha256"));

        await Assert.That(hashes.Count).IsEqualTo(expected.Length);
        for (var n = 0; n < hashes.Count; n++)
        {
            await Assert.That(hashes[n]).IsEqualTo(expected[n]);
        }
    }

    /// <summary>Hashes the planes of a frame in the order a raw yuv or yuva file stores them.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The lowercase hexadecimal SHA-256.</returns>
    internal static string HashOf(VideoFrame frame)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(frame.Y);
        hash.AppendData(frame.U);
        hash.AppendData(frame.V);
        hash.AppendData(MemoryMarshal.AsBytes(frame.Y16.AsSpan()));
        hash.AppendData(MemoryMarshal.AsBytes(frame.U16.AsSpan()));
        hash.AppendData(MemoryMarshal.AsBytes(frame.V16.AsSpan()));
        hash.AppendData(frame.Alpha);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Hashes every picture, hands it back to the decoder, and empties the list.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="frames">The pictures.</param>
    /// <param name="hashes">Receives the hashes.</param>
    private static void HashAndRecycle(VideoDecoder decoder, List<VideoFrame> frames, List<string> hashes)
    {
        foreach (var frame in frames)
        {
            hashes.Add(HashOf(frame));
            decoder.Recycle(frame);
        }

        frames.Clear();
    }

    /// <summary>Decodes every picture of a file's first video track.</summary>
    /// <param name="name">The fixture name.</param>
    /// <returns>The pictures, in output order.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    /// <exception cref="NotSupportedException">No decoder handles the track.</exception>
    private static List<VideoFrame> Decode(string name)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, FixtureFolder, name)) ?? throw new InvalidDataException($"{name} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        using var decoder = VideoDecoders.Create(container.Tracks[index]) ?? throw new NotSupportedException($"No decoder for {name}.");
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == index)
            {
                decoder.Decode(packet, frames);
            }
        }

        decoder.Flush(frames);
        return frames;
    }
}
