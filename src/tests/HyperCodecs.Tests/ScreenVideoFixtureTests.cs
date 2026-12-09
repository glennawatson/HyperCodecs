// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Video.ScreenVideo;

namespace HyperCodecs.Tests;

/// <summary>Checks Screen Video decoding against FFmpeg's encoded files and FFmpeg's decoded pixels.</summary>
public sealed class ScreenVideoFixtureTests
{
    /// <summary>The width of the small fixtures' pictures.</summary>
    private const int SmallWidth = 72;

    /// <summary>The height of the small fixtures' pictures.</summary>
    private const int SmallHeight = 50;

    /// <summary>The frames of the small fixtures.</summary>
    private const int SmallFrames = 12;

    /// <summary>The width of the large fixtures' pictures.</summary>
    private const int LargeWidth = 640;

    /// <summary>The height of the large fixtures' pictures.</summary>
    private const int LargeHeight = 360;

    /// <summary>The frames of the large fixtures.</summary>
    private const int LargeFrames = 8;

    /// <summary>The folder next to the test assembly that holds the fixtures.</summary>
    private const string FixtureFolder = "Fixtures";

    /// <summary>The bytes of one blue, green and red pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>The offset of the green byte in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The offset of the red byte in a pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>The number of times the recycling test decodes the file.</summary>
    private const int PassCount = 2;

    /// <summary>Checks that every picture's pixels, before conversion, are the ones FFmpeg's decoder gives for the same file.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="codec">The codec the file's video track must name.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="frameCount">The number of pictures.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    /// <exception cref="InvalidOperationException">The track has no Screen Video decoder.</exception>
    [Test]
    [Arguments("flv-screenvideo-v1", MediaCodec.ScreenVideo, SmallWidth, SmallHeight, SmallFrames)]
    [Arguments("flv-screenvideo2-truecolor", MediaCodec.ScreenVideo2, SmallWidth, SmallHeight, SmallFrames)]
    [Arguments("flv-screenvideo2-hybrid", MediaCodec.ScreenVideo2, SmallWidth, SmallHeight, SmallFrames)]
    [Arguments("flv-screenvideo2-palette", MediaCodec.ScreenVideo2, SmallWidth, SmallHeight, SmallFrames)]
    [Arguments("flv-screenvideo-v1-large", MediaCodec.ScreenVideo, LargeWidth, LargeHeight, LargeFrames)]
    [Arguments("flv-screenvideo2-truecolor-large", MediaCodec.ScreenVideo2, LargeWidth, LargeHeight, LargeFrames)]
    [Arguments("flv-screenvideo2-hybrid-large", MediaCodec.ScreenVideo2, LargeWidth, LargeHeight, LargeFrames)]
    public async Task Decode_FfmpegFile_GivesFfmpegPixels(string name, MediaCodec codec, int width, int height, int frameCount, CancellationToken cancellationToken)
    {
        var expected = await File.ReadAllLinesAsync(FixturePath($"{name}.sha256"), cancellationToken);
        using var container = MediaContainers.Open(FixturePath($"{name}.flv")) ?? throw new InvalidDataException($"{name} did not open.");
        var track = container.Tracks[container.FindTrack(MediaTrackKind.Video)];
        await Assert.That(track.Codec).IsEqualTo(codec);
        await Assert.That(track.Width).IsEqualTo(width);
        await Assert.That(track.Height).IsEqualTo(height);
        using var decoder = VideoDecoders.Create(track) as ScreenVideoDecoder ?? throw new InvalidOperationException("The track has no Screen Video decoder.");
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        var count = 0;
        while (container.ReadPacket(packet))
        {
            decoder.Decode(packet, frames, cancellationToken);
            await Assert.That(Convert.ToHexStringLower(SHA256.HashData(decoder.Pixels))).IsEqualTo(expected[count]);
            await AssertPlanesMatchPixels(frames.Single(), decoder.Pixels.ToArray(), width, height);
            decoder.Recycle(frames.Single());
            frames.Clear();
            count++;
        }

        await Assert.That(count).IsEqualTo(frameCount);
    }

    /// <summary>Checks that decoding again after a reset, with pictures handed back and reused, gives the same pixels.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    /// <exception cref="InvalidOperationException">The track has no Screen Video decoder.</exception>
    [Test]
    public async Task Decode_AfterResetWithRecycledFrames_GivesTheSamePixels(CancellationToken cancellationToken)
    {
        const string Name = "flv-screenvideo2-truecolor";
        var expected = await File.ReadAllLinesAsync(FixturePath($"{Name}.sha256"), cancellationToken);
        using var container = MediaContainers.Open(FixturePath($"{Name}.flv")) ?? throw new InvalidDataException($"{Name} did not open.");
        using var decoder = VideoDecoders.Create(container.Tracks[container.FindTrack(MediaTrackKind.Video)]) as ScreenVideoDecoder
            ?? throw new InvalidOperationException("The track has no Screen Video decoder.");
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        for (var pass = 0; pass < PassCount; pass++)
        {
            decoder.Reset();
            _ = container.Seek(TimeSpan.Zero);
            var count = 0;
            while (container.ReadPacket(packet))
            {
                decoder.Decode(packet, frames, cancellationToken);
                await Assert.That(Convert.ToHexStringLower(SHA256.HashData(decoder.Pixels))).IsEqualTo(expected[count]);
                decoder.Recycle(frames.Single());
                frames.Clear();
                count++;
            }
        }
    }

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The path.</returns>
    private static string FixturePath(string fileName) => Path.Combine(AppContext.BaseDirectory, FixtureFolder, fileName);

    /// <summary>Checks a picture's planes against the full-range BT.601 conversion of its pixels, worked out with 64-bit arithmetic.</summary>
    /// <param name="frame">The decoded picture.</param>
    /// <param name="pixels">The blue, green and red bytes of the picture, top row first.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertPlanesMatchPixels(VideoFrame frame, byte[] pixels, int width, int height)
    {
        await Assert.That(frame.Width).IsEqualTo(width);
        await Assert.That(frame.ChromaWidth).IsEqualTo(width);
        await Assert.That(frame.ChromaHeight).IsEqualTo(height);
        var mismatches = 0;
        for (var index = 0; index < width * height; index++)
        {
            var offset = index * PixelBytes;
            var expected = ScreenVideoReference.Convert(pixels[offset], pixels[offset + GreenOffset], pixels[offset + RedOffset]);
            if (frame.Y[index] != expected.Luma || frame.U[index] != expected.BlueDifference || frame.V[index] != expected.RedDifference)
            {
                mismatches++;
            }
        }

        await Assert.That(mismatches).IsEqualTo(0);
    }
}
