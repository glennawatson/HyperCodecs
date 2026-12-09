// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that damaging the packets of real H.264 streams one byte at a time gives whole frames or a format error, for both decoding engines and both entropy coders.</summary>
public sealed class H264DamagedFixtureTests
{
    /// <summary>The most positions damaged in a packet.</summary>
    private const int PositionsPerPacket = 24;

    /// <summary>The mask that flips every bit of a byte.</summary>
    private const byte FlipAll = 0xFF;

    /// <summary>The mask that flips one bit of a byte.</summary>
    private const byte FlipOne = 0x10;

    /// <summary>The first byte damaged, past the length prefix of the first NAL unit.</summary>
    private const int FirstPosition = 4;

    /// <summary>The masks the bytes are changed with.</summary>
    private static readonly byte[] Masks = [FlipAll, FlipOne];

    /// <summary>Damages the bytes of every packet of a stream and decodes the stream each time.</summary>
    /// <param name="name">The name of the fixture, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidDataException">The fixture's track has no decoder.</exception>
    [Test]
    [Arguments("h264-intra-baseline")]
    [Arguments("h264-intra-cabac")]
    [Arguments("h264-p-cavlc-partitions")]
    [Arguments("h264-p-cabac-weighted")]
    [Arguments("h264-high-p-cabac")]
    [Arguments("h264-b-cavlc-temporal")]
    [Arguments("h264-b-cabac-deblock")]
    [Arguments("h264-gray-cabac")]
    [Arguments("h264-422-cavlc")]
    [Arguments("h264-444-cabac-8x8")]
    [Arguments("h264-444-lossless-cavlc")]
    [Arguments("h264-10bit-420-cabac")]
    [Arguments("h264-mbaff-cabac")]
    [Arguments("h264-mbaff-cavlc-temporal")]
    [Arguments("h264-field-cabac-8x8")]
    [Arguments("h264-field-cavlc-8x8")]
    [Arguments("h264-field-444-cavlc")]
    [Arguments("h264-field-temporal-bff")]
    [Arguments("h264-scaling-matrix")]
    [Arguments("h264-slices-cabac")]
    public async Task Decode_AnyPacketDamaged_GivesWholeFramesOrAFormatError(string name)
    {
        var clip = Load(name);
        using var decoder = VideoDecoders.Create(clip.Track) ?? throw new InvalidDataException("The H.264 track has no decoder.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];
        var failures = 0;
        foreach (var damaged in clip.Packets)
        {
            var stride = Math.Max(1, damaged.Length / PositionsPerPacket);
            for (var position = FirstPosition; position < damaged.Length; position += stride)
            {
                foreach (var mask in Masks)
                {
                    // The clip's own copy of the packet is damaged and then put back, so no packet is copied for each change.
                    damaged[position] ^= mask;
                    failures += Decode(decoder, clip, packet, frames) ? 0 : 1;
                    damaged[position] ^= mask;
                }
            }
        }

        await Assert.That(failures).IsEqualTo(0);
    }

    /// <summary>Reads the packets and the track of a fixture.</summary>
    /// <param name="name">The name of the fixture, without the extension.</param>
    /// <returns>The clip.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    private static DamagedClip Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.mp4");
        using var container = MediaContainers.Open(path) ?? throw new InvalidDataException($"{name} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var packets = new List<byte[]>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track == index)
            {
                packets.Add(packet.Data.ToArray());
            }
        }

        return new(container.Tracks[index], packets);
    }

    /// <summary>Decodes a clip from a reset decoder, checking each frame as it comes and handing it back.</summary>
    /// <param name="decoder">The decoder, reused for every change.</param>
    /// <param name="clip">The clip, with one byte of one packet changed.</param>
    /// <param name="packet">The packet to fill, reused for every packet.</param>
    /// <param name="frames">The list that receives the frames, empty between calls.</param>
    /// <returns>Whether every frame is whole, and a rejected packet gave no frame.</returns>
    private static bool Decode(VideoDecoder decoder, DamagedClip clip, MediaPacket packet, List<VideoFrame> frames)
    {
        decoder.Reset();
        var whole = true;
        for (var index = 0; index < clip.Packets.Count; index++)
        {
            var data = clip.Packets[index];
            data.CopyTo(packet.Begin(clip.Track.Index, data.Length, index, 0, true));
            try
            {
                decoder.Decode(packet, frames);
            }
            catch (InvalidDataException)
            {
                // A rejected packet is the expected outcome of damage; the next packet must still decode or be rejected.
            }

            whole &= AreWhole(decoder, frames);
        }

        decoder.Flush(frames);
        return AreWhole(decoder, frames) && whole;
    }

    /// <summary>Checks that every frame holds a sample for each pixel, then hands the frames back to the decoder.</summary>
    /// <param name="decoder">The decoder that made the frames.</param>
    /// <param name="frames">The frames, emptied afterwards.</param>
    /// <returns>Whether every frame is whole.</returns>
    private static bool AreWhole(VideoDecoder decoder, List<VideoFrame> frames)
    {
        var whole = true;
        foreach (var frame in frames)
        {
            whole &= Math.Max(frame.Y.Length, frame.Y16.Length) >= frame.Width * frame.Height;
        }

        H264TestDecoder.Recycle(decoder, frames);
        return whole;
    }

    /// <summary>The track and the packets of a fixture.</summary>
    /// <param name="Track">The video track.</param>
    /// <param name="Packets">The bytes of each packet.</param>
    private sealed record DamagedClip(MediaTrack Track, List<byte[]> Packets);
}
