// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped VP6 pictures, colour and alpha, range and Huffman coded.</summary>
public sealed class Vp6DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The width of the clip in macroblocks.</summary>
    private const int Columns = 3;

    /// <summary>The height of the clip in macroblocks.</summary>
    private const int Rows = 2;

    /// <summary>The seed of the clip's random levels.</summary>
    private const uint LevelSeed = 6;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes of a VP6A colour picture length.</summary>
    private const int AlphaLengthBytes = 3;

    /// <summary>The most bytes of random data tried as a packet.</summary>
    private const int LongestRandomPacket = 64;

    /// <summary>Checks that one damaged picture in a clip only ever gives whole frames or a format error.</summary>
    /// <param name="usesHuffman">Whether the clip's coefficients are Huffman coded.</param>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Decode_DamagedPicture_GivesWholeFramesOrAFormatError(bool usesHuffman, CancellationToken cancellationToken)
    {
        var clip = Clip(usesHuffman);
        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (picture, length, bit) => new Mutation(picture, length, bit))
            .Sample(mutation => CheckClip(clip, mutation, MediaCodec.Vp6Flash, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that damaged VP6A packets only ever give whole frames or a format error.</summary>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    public void Decode_DamagedAlphaPacket_GivesWholeFramesOrAFormatError(CancellationToken cancellationToken)
    {
        var colour = Clip(false);
        var alpha = Clip(true);
        List<byte[]> clip = [];
        for (var index = 0; index < colour.Count; index++)
        {
            var length = colour[index].Length;
            clip.Add([(byte)(length >> (ByteBits + ByteBits)), (byte)(length >> ByteBits), (byte)length, .. colour[index], .. alpha[index]]);
        }

        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (picture, length, bit) => new Mutation(picture, length, bit))
            .Sample(mutation => CheckClip(clip, mutation, MediaCodec.Vp6Alpha, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that random bytes as a first packet only ever give a whole frame or a format error.</summary>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    public void Decode_RandomPacket_GivesAWholeFrameOrAFormatError(CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data => CheckPacket(data, MediaCodec.Vp6Alpha, cancellationToken) && CheckPacket(data, MediaCodec.Vp6Flash, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1);

    /// <summary>Decodes a clip with one picture damaged.</summary>
    /// <param name="clip">The pictures.</param>
    /// <param name="mutation">Which picture to damage, its new length and the bit to flip.</param>
    /// <param name="codec">The codec of the track.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every packet gave a whole frame or a format error and nothing else.</returns>
    private static bool CheckClip(List<byte[]> clip, Mutation mutation, MediaCodec codec, CancellationToken cancellationToken)
    {
        using var decoder = CreateDecoder(codec);
        for (var index = 0; index < clip.Count; index++)
        {
            var data = clip[index];
            if (index == mutation.Picture)
            {
                data = Damage(data, mutation, codec == MediaCodec.Vp6Alpha ? AlphaLengthBytes : 0);
            }

            if (!DecodeIsWholeOrRejected(decoder, data, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Decodes one packet with a new decoder.</summary>
    /// <param name="data">The packet data.</param>
    /// <param name="codec">The codec of the track.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the packet gave a whole frame or a format error and nothing else.</returns>
    private static bool CheckPacket(byte[] data, MediaCodec codec, CancellationToken cancellationToken)
    {
        using var decoder = CreateDecoder(codec);
        return DecodeIsWholeOrRejected(decoder, data, cancellationToken);
    }

    /// <summary>Creates a decoder for a track of unknown size.</summary>
    /// <param name="codec">The codec of the track.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The decoder refused the track.</exception>
    private static Vp6Decoder CreateDecoder(MediaCodec codec) =>
        Vp6Decoder.Create(new(0, MediaTrackKind.Video, codec, 0, 0, 0, 0, 0, default)) ?? throw new InvalidOperationException("The VP6 decoder refused the track.");

    /// <summary>Decodes a packet and checks the outcome.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="data">The packet data.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the packet gave one frame whose planes match its size, or a format error with no frame.</returns>
    private static bool DecodeIsWholeOrRejected(Vp6Decoder decoder, byte[] data, CancellationToken cancellationToken)
    {
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        List<VideoFrame> frames = [];
        try
        {
            decoder.Decode(packet, frames, cancellationToken);
            var frame = frames[0];
            return frames.Count == 1 && frame.Y.Length == frame.Width * frame.Height && frame.U.Length == frame.ChromaWidth * frame.ChromaHeight;
        }
        catch (InvalidDataException)
        {
            return frames.Count == 0;
        }
    }

    /// <summary>Truncates a picture and flips one bit after its fixed prefix.</summary>
    /// <param name="data">The picture.</param>
    /// <param name="mutation">The new length and the bit to flip.</param>
    /// <param name="prefix">The bytes left alone at the start.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] data, Mutation mutation, int prefix)
    {
        var copy = data.AsSpan(0, mutation.Length % (data.Length + 1)).ToArray();
        if (copy.Length > prefix)
        {
            var bit = mutation.Bit % ((copy.Length - prefix) * ByteBits);
            copy[prefix + (bit / ByteBits)] ^= (byte)(1 << (bit % ByteBits));
        }

        return copy;
    }

    /// <summary>Encodes a key picture and an inter picture that uses every mode.</summary>
    /// <param name="usesHuffman">Whether the coefficients are Huffman coded.</param>
    /// <returns>The pictures.</returns>
    private static List<byte[]> Clip(bool usesHuffman)
    {
        var random = new Vp6TestRandom(LevelSeed);
        var key = new Vp6TestMacroblock[Columns * Rows];
        var inter = new Vp6TestMacroblock[Columns * Rows];
        Vp6Mode[] modes = [Vp6Mode.InterDelta, Vp6Mode.InterNearest, Vp6Mode.GoldenDelta, Vp6Mode.InterNear, Vp6Mode.Intra, Vp6Mode.GoldenNoVector];
        for (var index = 0; index < key.Length; index++)
        {
            key[index] = Vp6TestClips.RandomLevels(random, Vp6Mode.Intra);
            inter[index] = Vp6TestClips.RandomLevels(random, modes[index]) with { DeltaX = index - Columns, DeltaY = Rows - index };
        }

        Vp6TestPictureStep[] steps =
        [
            new(new() { Columns = Columns, Rows = Rows, IsSeparate = usesHuffman, UsesHuffman = usesHuffman }, key),
            new(new() { IsKey = false, IsSeparate = usesHuffman, UsesHuffman = usesHuffman, UsesLoopFilter = true }, inter),
        ];
        return Vp6TestClips.Encode(steps, static options => options);
    }

    /// <summary>One damaged picture.</summary>
    /// <param name="Picture">The picture to damage.</param>
    /// <param name="Length">Gives the new length, modulo one more than the picture's length.</param>
    /// <param name="Bit">Gives the bit to flip, modulo the bits after the fixed prefix.</param>
    private readonly record struct Mutation(int Picture, int Length, int Bit);
}
