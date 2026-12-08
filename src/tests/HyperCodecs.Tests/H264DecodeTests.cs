// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that H.264 pictures decode to the same samples as an independent decoder gave.</summary>
public sealed class H264DecodeTests
{
    /// <summary>Checks that every picture has the samples the independent decoder gave, by comparing a hash of each frame's three planes.</summary>
    /// <param name="name">The name of the H.264 file and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h264-intra-baseline")]
    [Arguments("h264-intra-cabac")]
    [Arguments("h264-p-cavlc-multiref")]
    [Arguments("h264-p-cavlc-partitions")]
    [Arguments("h264-deblock-intra")]
    [Arguments("h264-deblock-p")]
    [Arguments("h264-deblock-offsets")]
    [Arguments("h264-p-cabac")]
    [Arguments("h264-p-cabac-weighted")]
    [Arguments("h264-p-cabac-fade")]
    [Arguments("h264-high-intra-cavlc")]
    [Arguments("h264-high-intra-cabac")]
    [Arguments("h264-high-p-cavlc")]
    [Arguments("h264-high-p-cabac")]
    [Arguments("h264-high-p-cabac-mandelbrot")]
    [Arguments("h264-b-cavlc-spatial")]
    [Arguments("h264-b-cavlc-temporal")]
    [Arguments("h264-b-cavlc-deblock")]
    [Arguments("h264-b-cavlc-implicit")]
    [Arguments("h264-b-cavlc-pyramid")]
    [Arguments("h264-b-cavlc-high")]
    [Arguments("h264-b-cabac-spatial")]
    [Arguments("h264-b-cabac-deblock")]
    [Arguments("h264-b-cabac-high")]
    [Arguments("h264-b-cabac-default")]
    public Task Pictures_MatchTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name);

    /// <summary>
    /// Checks that a track configured with parameter sets written as a byte stream, whose packets carry start codes as MPEG transport
    /// streams carry them, decodes to the same pictures and reports the same reordering depth as the MP4 form.
    /// </summary>
    /// <param name="name">The name of the H.264 file and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    [Test]
    [Arguments("h264-intra-baseline")]
    [Arguments("h264-p-cabac")]
    [Arguments("h264-b-cabac-high")]
    public async Task Pictures_ByteStreamTrack_MatchTheReferenceSampleForSample(string name)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        using var container = MediaContainers.Open(Path.Combine(folder, $"{name}.mp4")) ?? throw new InvalidDataException($"{name} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var record = container.Tracks[index];
        var lengthSize = H264TestByteStream.LengthSizeOf(record.Configuration.Span);
        var track = record with { Configuration = H264TestByteStream.Configuration(record.Configuration.Span) };
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidDataException("The H.264 track has no decoder.");
        var frames = new List<VideoFrame>();
        var packet = new MediaPacket();
        var rewritten = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            var data = H264TestByteStream.Packet(packet.Data, lengthSize);
            data.CopyTo(rewritten.Begin(index, data.Length, packet.Time, packet.Duration, packet.IsKey));
            decoder.Decode(rewritten, frames);
        }

        decoder.Flush(frames);
        var expected = await File.ReadAllLinesAsync(Path.Combine(folder, $"{name}.sha256"));
        await Assert.That(frames.ConvertAll(VideoFixtures.HashOf)).IsEquivalentTo(expected);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(VideoDecoders.ReorderDepth(record));
    }
}
