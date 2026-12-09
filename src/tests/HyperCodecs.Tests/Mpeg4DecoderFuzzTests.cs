// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped MPEG-4 Part 2 pictures and random bytes.</summary>
public sealed class Mpeg4DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most bytes of random data tried as a packet.</summary>
    private const int LongestRandomPacket = 96;

    /// <summary>The outcome of decoding a damaged packet.</summary>
    private enum Outcome
    {
        /// <summary>Every frame was whole.</summary>
        Whole = 0,

        /// <summary>The packet was rejected with a format error and gave no frame.</summary>
        Rejected = 1,

        /// <summary>Something else happened: a frame with the wrong plane sizes, or a frame before a rejection.</summary>
        Broken = 2,
    }

    /// <summary>Checks that one damaged picture in a clip only ever gives whole frames or a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mpeg4-simple-ip.mp4")]
    [Arguments("mpeg4-bframes.mp4")]
    [Arguments("mpeg4-qpel.mp4")]
    [Arguments("mpeg4-partitioned.mp4")]
    [Arguments("mpeg4-resync.mp4")]
    [Arguments("mpeg4-interlaced.avi")]
    [Arguments("mpeg4-gmc.avi")]
    [Arguments("mpeg4-short-header.avi")]
    [Arguments("mpeg4-divx-packed.avi")]
    public async Task Decode_DamagedPicture_GivesWholeFramesOrAFormatError(string name)
    {
        var clip = Packets(name, out var track);
        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (picture, length, bit) => new Mutation(picture, length, bit))
            .Sample(mutation => CheckClip(track, clip, mutation), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(clip.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes after a valid layer header only ever give whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomPacket_GivesWholeFramesOrAFormatError()
    {
        var track = Mpeg4TestStreams.Track(new());
        var rejected = 0;
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data =>
            {
                var outcome = Decode(track, [0, 0, 1, Mpeg4TestPlane.StartCode, .. data]);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that random configuration bytes only ever give a decoder or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_RandomConfiguration_GivesADecoderOrAFormatError()
    {
        var rejected = 0;
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data =>
            {
                var outcome = Decode(new(0, MediaTrackKind.Video, MediaCodec.Mpeg4Visual, 0, 0, 0, 0, 0, data), data);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Reads the coded pictures of a file.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <param name="track">The video track.</param>
    /// <returns>The pictures.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    private static List<byte[]> Packets(string name, out MediaTrack track)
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

    /// <summary>Decodes a clip with one picture damaged.</summary>
    /// <param name="track">The video track.</param>
    /// <param name="clip">The pictures.</param>
    /// <param name="mutation">Which picture to damage, its new length and the bit to flip.</param>
    /// <returns>Whether no packet broke the decoder's promise.</returns>
    private static bool CheckClip(MediaTrack track, List<byte[]> clip, Mutation mutation)
    {
        using var decoder = Required.Value(VideoDecoders.Create(track));
        for (var index = 0; index < clip.Count; index++)
        {
            var data = index == mutation.Picture ? Damage(clip[index], mutation) : clip[index];
            if (DecodePacket(decoder, data) == Outcome.Broken)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Makes a decoder for a track, if it can, and decodes one packet with it.</summary>
    /// <param name="track">The video track.</param>
    /// <param name="data">The packet data.</param>
    /// <returns>The outcome; a track that does not make a decoder counts as rejected.</returns>
    private static Outcome Decode(MediaTrack track, byte[] data)
    {
        VideoDecoder? decoder = null;
        try
        {
            decoder = VideoDecoders.Create(track);
            return decoder is null ? Outcome.Rejected : DecodePacket(decoder, data);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return Outcome.Rejected;
        }
        finally
        {
            decoder?.Dispose();
        }
    }

    /// <summary>Decodes a packet and checks the outcome.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="data">The packet data.</param>
    /// <returns>The outcome.</returns>
    private static Outcome DecodePacket(VideoDecoder decoder, byte[] data)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        List<VideoFrame> frames = [];
        try
        {
            decoder.Decode(packet, frames);
            return frames.TrueForAll(static frame => frame.Y.Length == frame.Width * frame.Height && frame.U.Length == frame.ChromaWidth * frame.ChromaHeight)
                ? Outcome.Whole
                : Outcome.Broken;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return frames.Count == 0 ? Outcome.Rejected : Outcome.Broken;
        }
    }

    /// <summary>Truncates a picture and flips one bit.</summary>
    /// <param name="data">The picture.</param>
    /// <param name="mutation">The new length and the bit to flip.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] data, Mutation mutation)
    {
        var copy = data.AsSpan(0, mutation.Length % (data.Length + 1)).ToArray();
        if (copy.Length > 0)
        {
            var bit = mutation.Bit % (copy.Length * ByteBits);
            copy[bit / ByteBits] ^= (byte)(1 << (bit % ByteBits));
        }

        return copy;
    }

    /// <summary>One damaged picture.</summary>
    /// <param name="Picture">The picture to damage.</param>
    /// <param name="Length">Gives the new length, modulo one more than the picture's length.</param>
    /// <param name="Bit">Gives the bit to flip, modulo the bits of the shortened picture.</param>
    private readonly record struct Mutation(int Picture, int Length, int Bit);
}
