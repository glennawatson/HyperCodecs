// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped H.264 pictures in both decoding engines.</summary>
public sealed class H264DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The most bytes of random data tried as a packet.</summary>
    private const int LongestRandomPacket = 96;

    /// <summary>The seed of the first macroblock of the intra picture.</summary>
    private const int FirstSeed = 3;

    /// <summary>The picture order count of the predicted picture.</summary>
    private const int PredictedOrder = 4;

    /// <summary>The frame number of the bidirectional picture.</summary>
    private const int BidirectionalFrame = 2;

    /// <summary>The picture order count of the bidirectional picture.</summary>
    private const int BidirectionalOrder = 2;

    /// <summary>Checks that one damaged picture in a clip only ever gives whole frames or a format error.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Decode_DamagedPicture_GivesWholeFramesOrAFormatError(bool interlaced, CancellationToken cancellationToken)
    {
        var sequenceParameterSet = H264FullDecoderTests.SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var clip = Clip(sequenceParameterSet, pictureParameterSet);
        Gen.Select(Gen.Int[0, clip.Count - 1], Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], static (picture, length, bit) => new Mutation(picture, length, bit))
            .Sample(mutation => CheckClip(sequenceParameterSet, pictureParameterSet, clip, mutation, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that random bytes as a packet only ever give whole frames or a format error.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <param name="cancellationToken">Cancels generated cases and decoding.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Decode_RandomPacket_GivesWholeFramesOrAFormatError(bool interlaced, CancellationToken cancellationToken)
    {
        var sequenceParameterSet = H264FullDecoderTests.SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data => CheckPacket(sequenceParameterSet, pictureParameterSet, data, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1);
    }

    /// <summary>Decodes a clip with one NAL unit damaged.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="clip">The NAL units of each picture.</param>
    /// <param name="mutation">Which picture to damage, its new length and the bit to flip.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every packet gave whole frames or a format error and nothing else.</returns>
    private static bool CheckClip(
        H264TestSequenceParameterSet sequenceParameterSet,
        H264TestPictureParameterSet pictureParameterSet,
        List<byte[][]> clip,
        Mutation mutation,
        CancellationToken cancellationToken)
    {
        using var decoder = H264TestDecoder.Create(sequenceParameterSet, pictureParameterSet);
        for (var index = 0; index < clip.Count; index++)
        {
            var units = clip[index];
            if (index == mutation.Picture)
            {
                units = [.. units];
                var which = mutation.Length % units.Length;
                units[which] = Damage(units[which], mutation);
            }

            if (!DecodeIsWholeOrRejected(decoder, units, index, cancellationToken))
            {
                return false;
            }
        }

        return FlushIsWhole(decoder);
    }

    /// <summary>Decodes one packet of random bytes with a new decoder.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="data">The packet data.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the packet gave whole frames or a format error and nothing else.</returns>
    private static bool CheckPacket(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, byte[] data, CancellationToken cancellationToken)
    {
        using var decoder = H264TestDecoder.Create(sequenceParameterSet, pictureParameterSet);
        return DecodeIsWholeOrRejected(decoder, [data], 0, cancellationToken) && FlushIsWhole(decoder);
    }

    /// <summary>Decodes a packet and checks the outcome.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="units">The NAL units of the packet.</param>
    /// <param name="time">The presentation time.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every frame is whole, or the packet gave a format error with no frame.</returns>
    private static bool DecodeIsWholeOrRejected(H264Decoder decoder, byte[][] units, int time, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<VideoFrame> frames = [];
        try
        {
            decoder.Decode(H264TestDecoder.MakePacket(units, time), frames);
            return AllWhole(frames);
        }
        catch (InvalidDataException)
        {
            return frames.Count == 0;
        }
    }

    /// <summary>Flushes a decoder and checks every frame it holds is whole.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <returns>Whether every frame is whole.</returns>
    private static bool FlushIsWhole(H264Decoder decoder)
    {
        List<VideoFrame> frames = [];
        decoder.Flush(frames);
        return AllWhole(frames);
    }

    /// <summary>Checks that the planes of every frame match its size.</summary>
    /// <param name="frames">The frames.</param>
    /// <returns>Whether every frame is whole.</returns>
    private static bool AllWhole(List<VideoFrame> frames)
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

    /// <summary>Truncates a NAL unit and flips one bit after its header byte.</summary>
    /// <param name="data">The NAL unit.</param>
    /// <param name="mutation">The new length and the bit to flip.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] data, Mutation mutation)
    {
        var copy = data.AsSpan(0, mutation.Length % (data.Length + 1)).ToArray();
        if (copy.Length > 1)
        {
            var bit = mutation.Bit % ((copy.Length - 1) * ByteBits);
            copy[1 + (bit / ByteBits)] ^= (byte)(1 << (bit % ByteBits));
        }

        return copy;
    }

    /// <summary>Makes an intra picture, a predicted picture and a bidirectional picture between them.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <returns>The NAL units of each picture.</returns>
    private static List<byte[][]> Clip(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet)
    {
        var count = sequenceParameterSet.FrameMacroblocks;
        return
        [
            new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = H264FullDecoderTests.Seeds(FirstSeed, count) }.Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = PredictedOrder, Macroblocks = H264FullDecoderTests.Seeds(FirstSeed, count) }
            .Build(sequenceParameterSet, pictureParameterSet),
            new H264TestSlice
            {
                Type = H264TestSlice.BidirectionalType,
                FrameNumber = BidirectionalFrame,
                OrderLeastSignificantBits = BidirectionalOrder,
                ReferenceIndicator = 0,
                Macroblocks = H264FullDecoderTests.SkippedSeeds(count),
            }.Build(sequenceParameterSet, pictureParameterSet),
        ];
    }

    /// <summary>Which picture to damage, to what length, and which bit to flip.</summary>
    /// <param name="Picture">The picture's index.</param>
    /// <param name="Length">A number that picks the new length of the NAL unit and which unit it is.</param>
    /// <param name="Bit">A number that picks the bit to flip.</param>
    private readonly record struct Mutation(int Picture, int Length, int Bit);
}
