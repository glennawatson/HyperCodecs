// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped MPEG-1 and MPEG-2 pictures, random slice data and random configuration.</summary>
public sealed partial class MpegVideoDecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most bytes of random slice data tried.</summary>
    private const int LongestRandomSlice = 160;

    /// <summary>The width and height declared for the track.</summary>
    private const int Side = 16;

    /// <summary>The first slice start code value.</summary>
    private const byte FirstSliceMarker = 1;

    /// <summary>The last slice start code value.</summary>
    private const byte LastSliceMarker = 0xAF;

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
    [Arguments("avi-mpeg2.avi")]
    [Arguments("avi-mpeg1-alaw.avi")]
    public async Task Decode_DamagedPicture_GivesWholeFramesOrAFormatError(string name)
    {
        var clip = MpegVideoTestPackets.Read(name, out var track);
        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (picture, length, bit) => new Mutation(picture, length, bit))
            .Sample(mutation => CheckClip(track, clip, mutation), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(clip.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes in place of the slice data only ever give whole frames or a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("avi-mpeg2.avi")]
    [Arguments("avi-mpeg1-alaw.avi")]
    public async Task Decode_RandomSliceData_GivesWholeFramesOrAFormatError(string name)
    {
        var clip = MpegVideoTestPackets.Read(name, out var track);
        var rejected = 0;
        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Byte[FirstSliceMarker, LastSliceMarker], Gen.Byte.Array[0, LongestRandomSlice], static (picture, row, data) => new RandomSlice(picture, row, data))
            .Sample(
                slice =>
                {
                    var outcome = DecodeAfterHeaders(track, clip, slice);
                    rejected += outcome == Outcome.Rejected ? 1 : 0;
                    return outcome != Outcome.Broken;
                },
                seed: Seed,
                iter: Cases,
                threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that random configuration bytes only ever give a decoder or a format error.</summary>
    /// <param name="codec">The codec of the track.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video)]
    public async Task Create_RandomConfiguration_GivesADecoderOrAFormatError(MediaCodec codec)
    {
        var rejected = 0;
        Gen.Byte.Array[0, LongestRandomSlice].Sample(
            data =>
            {
                byte[] configuration = [0, 0, 1, 0xB3, .. data];
                var outcome = Decode(new(0, MediaTrackKind.Video, codec, 0, 0, 0, Side, Side, configuration), configuration);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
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

    /// <summary>Decodes a clip up to a picture, whose slice data is replaced by random bytes.</summary>
    /// <param name="track">The video track.</param>
    /// <param name="clip">The pictures.</param>
    /// <param name="slice">The picture to change and its new slice.</param>
    /// <returns>The outcome of the changed picture, or broken if an earlier unchanged picture broke.</returns>
    private static Outcome DecodeAfterHeaders(MediaTrack track, List<byte[]> clip, RandomSlice slice)
    {
        using var decoder = Required.Value(VideoDecoders.Create(track));
        for (var index = 0; index < slice.Picture; index++)
        {
            if (DecodePacket(decoder, clip[index]) == Outcome.Broken)
            {
                return Outcome.Broken;
            }
        }

        var headers = HeadersBeforeFirstSlice(clip[slice.Picture]);
        return DecodePacket(decoder, [.. headers, 0, 0, 1, slice.Row, .. slice.Data]);
    }

    /// <summary>Finds the bytes of a picture packet that come before its first slice start code.</summary>
    /// <param name="data">The picture packet.</param>
    /// <returns>The sequence, group and picture headers.</returns>
    private static byte[] HeadersBeforeFirstSlice(byte[] data)
    {
        ReadOnlySpan<byte> prefix = [0, 0, 1];
        var start = 0;
        while (start < data.Length)
        {
            var found = data.AsSpan(start).IndexOf(prefix);
            if (found < 0 || start + found + prefix.Length >= data.Length)
            {
                break;
            }

            var index = start + found;
            if (data[index + prefix.Length] is >= FirstSliceMarker and <= LastSliceMarker)
            {
                return data.AsSpan(0, index).ToArray();
            }

            start = index + 1;
        }

        return data;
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

    /// <summary>A picture whose slice data is random.</summary>
    /// <param name="Picture">The picture to change.</param>
    /// <param name="Row">The slice start code value.</param>
    /// <param name="Data">The slice bytes.</param>
    private readonly record struct RandomSlice(int Picture, byte Row, byte[] Data);
}
