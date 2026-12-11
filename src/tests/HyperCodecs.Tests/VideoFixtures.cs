// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Decodes video fixtures and checks their pictures against lists of frame hashes.</summary>
internal static class VideoFixtures
{
    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>The difference between adjacent rows in the gradient fixture.</summary>
    private const int RowFactor = 7;

    /// <summary>The difference between adjacent columns in the gradient fixture.</summary>
    private const int ColumnFactor = 3;

    /// <summary>Makes a square video fixture with different values on each plane.</summary>
    /// <param name="side">The luma plane's width and height.</param>
    /// <returns>The gradient picture.</returns>
    internal static VideoFrame Gradient(int side)
    {
        var frame = new VideoFrame(side, side, 0);
        for (var index = 0; index < frame.Y.Length; index++)
        {
            frame.Y[index] = GradientAt(index, side);
        }

        for (var index = 0; index < frame.U.Length; index++)
        {
            frame.U[index] = GradientAt(index, frame.ChromaWidth);
            frame.V[index] = (byte)(frame.U[index] + 1);
        }

        return frame;
    }

    /// <summary>Decodes a picture packet and returns its first frame.</summary>
    /// <param name="decoder">The decoder configured for the fixture.</param>
    /// <param name="bytes">The encoded picture.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The first decoded frame.</returns>
    internal static VideoFrame DecodeFirst(H263Decoder decoder, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 1, false));
        List<VideoFrame> pictures = [];
        decoder.Decode(packet, pictures, cancellationToken);
        return pictures[0];
    }

    /// <summary>Flushes the decoder and checks the returned frame buffers.</summary>
    /// <param name="decoder">The decoder that may hold delayed frames.</param>
    /// <returns>Whether its frames have full luma and chroma planes.</returns>
    internal static bool FlushIsWhole(VideoDecoder decoder)
    {
        List<VideoFrame> frames = [];
        decoder.Flush(frames);
        return AllWhole(frames);
    }

    /// <summary>Checks that the returned planes are large enough for the displayed frame.</summary>
    /// <param name="frames">The decoder output.</param>
    /// <returns>Whether all frames have enough luma and chroma samples.</returns>
    internal static bool AllWhole(List<VideoFrame> frames)
    {
        foreach (var frame in frames)
        {
            if (frame.Y.Length < frame.Width * frame.Height || frame.U.Length < frame.ChromaWidth * frame.ChromaHeight)
            {
                return false;
            }
        }

        return true;
    }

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

    /// <summary>Computes a gradient sample at a linear index in a plane.</summary>
    /// <param name="index">The sample index.</param>
    /// <param name="width">The number of samples per row.</param>
    /// <returns>The plane value.</returns>
    private static byte GradientAt(int index, int width) => (byte)(((index / width) * RowFactor) + ((index % width) * ColumnFactor));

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
