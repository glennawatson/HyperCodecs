// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Round-trips pictures made with random encoder options, then damages them and checks that only whole frames or a format error come back.</summary>
public sealed partial class H263DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 192;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The pictures encoded for each case.</summary>
    private const int Pictures = 3;

    /// <summary>The number of values of a yes or no choice.</summary>
    private const int Either = 2;

    /// <summary>The third byte of a picture start code, which also holds the first bits after it.</summary>
    private const byte PictureStartByte = 0x80;

    /// <summary>The most bytes of random picture data.</summary>
    private const int LongestRandomPicture = 160;

    /// <summary>The number of motion modes.</summary>
    private const int MotionModes = 5;

    /// <summary>The number of intra prediction modes.</summary>
    private const int IntraModes = 4;

    /// <summary>The number of advanced prediction modes.</summary>
    private const int AdvancedModes = 3;

    /// <summary>The first mode that uses the extended picture header.</summary>
    private const int FirstExtendedMotion = 2;

    /// <summary>The largest quantizer.</summary>
    private const int MaximumQuantizer = 31;

    /// <summary>The most macroblocks in a slice.</summary>
    private const int MostSliceMacroblocks = 8;

    /// <summary>The most columns in a rectangular slice.</summary>
    private const int MostSliceColumns = 3;

    /// <summary>The largest picture clock divisor.</summary>
    private const int MaximumDivisor = 127;

    /// <summary>The number of extra bits that change the pictures from one to the next.</summary>
    private const int PictureShift = 3;

    /// <summary>The factor that spreads the horizontal position over the sample range.</summary>
    private const int HorizontalSlope = 3;

    /// <summary>The factor that spreads the vertical position over the sample range.</summary>
    private const int VerticalSlope = 5;

    /// <summary>The number of random samples that break up the smooth picture.</summary>
    private const int NoiseSamples = 24;

    /// <summary>The picture sizes tried, one of which is not a multiple of a macroblock.</summary>
    private static readonly PictureSize[] Sizes =
    [
        new(16, 16),
        new(32, 32),
        new(48, 32),
        new(40, 24),
        new(64, 48),
        new(176, 144),
    ];

    /// <summary>The outcome of decoding a packet.</summary>
    private enum Outcome
    {
        /// <summary>Every frame was whole.</summary>
        Whole = 0,

        /// <summary>The packet was rejected with a format error and gave no frame.</summary>
        Rejected = 1,

        /// <summary>Something else happened: a frame with the wrong plane sizes, or a frame before a rejection.</summary>
        Broken = 2,
    }

    /// <summary>Checks that pictures made with random options decode whole.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomEncoderOptions_GivesWholeFrames()
    {
        var checkedCases = 0;
        Gen.Int[0, int.MaxValue].Sample(
            seed =>
            {
                var clip = Encode(seed);
                if (clip is null)
                {
                    return true;
                }

                checkedCases++;
                return DecodeAll(clip, clip.Packets) == Outcome.Whole;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(checkedCases).IsGreaterThan(0);
    }

    /// <summary>Checks that one damaged picture in a clip only ever gives whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedPicture_GivesWholeFramesOrAFormatError()
    {
        var checkedCases = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, Gen.Int[0, Pictures - 1], anyInt, anyInt, static (seed, picture, length, bit) => new Mutation(seed, picture, length, bit))
            .Sample(
                mutation =>
                {
                    var clip = Encode(mutation.Seed);
                    if (clip is null)
                    {
                        return true;
                    }

                    checkedCases++;
                    var packets = clip.Packets.ToList();
                    packets[mutation.Picture] = Damage(packets[mutation.Picture], mutation);
                    return DecodeAll(clip, packets) != Outcome.Broken;
                },
                seed: Seed,
                iter: Cases,
                threads: 1);
        await Assert.That(checkedCases).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a picture start code only ever give whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomPicture_GivesWholeFramesOrAFormatError()
    {
        var rejected = 0;
        var clip = Required.Value(Encode(0));
        Gen.Byte.Array[0, LongestRandomPicture].Sample(
            data =>
            {
                var outcome = DecodeAll(clip, [[0, 0, PictureStartByte, .. data]]);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases * Pictures,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Makes a clip from a seed.</summary>
    /// <param name="seed">The seed that chooses the options and the pictures.</param>
    /// <returns>The clip, or null when the encoder refuses the combination of options.</returns>
    private static EncodedClip? Encode(int seed)
    {
        var random = new SeededRandom(seed);
        var size = Sizes[random.Next(Sizes.Length)];
        var options = ChooseOptions(random);
        var quantizer = random.Next(1, MaximumQuantizer + 1);
        try
        {
            var encoder = H263Encoder.Create(size.Width, size.Height, quantizer, options);
            List<byte[]> packets = [];
            for (var index = 0; index < Pictures; index++)
            {
                var frame = MakePicture(size, seed, index);
                var destination = new ArrayBufferWriter<byte>();
                _ = encoder.Encode(frame, index == 0, destination, CancellationToken.None);
                packets.Add(destination.WrittenSpan.ToArray());
            }

            return new(size, packets);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Chooses encoder options, using the extended picture header whenever an option needs it.</summary>
    /// <param name="random">The source of choices.</param>
    /// <returns>The options.</returns>
    private static H263EncoderOptions ChooseOptions(SeededRandom random)
    {
        var mode = (H263MotionMode)random.Next(MotionModes);
        var modified = Flip(random);
        var intra = (H263IntraPrediction)random.Next(IntraModes);
        var clock = Flip(random) ? default : new H263PictureClock(random.Next(1, MaximumDivisor), Flip(random));
        var options = new H263EncoderOptions(mode, clock, default, modified, intra)
        {
            UseAlternativeInterCodes = Flip(random),
            AdvancedPrediction = (H263AdvancedPredictionMode)random.Next(AdvancedModes),
            UseDeblockingFilter = Flip(random),
            Slices = ChooseSlices(random),
        };
        return RequiresExtendedHeader(options) && (int)mode < FirstExtendedMotion ? options with { MotionMode = H263MotionMode.ExtendedBounded } : options;
    }

    /// <summary>Chooses slice options.</summary>
    /// <param name="random">The source of choices.</param>
    /// <returns>No slices, row slices, rectangular slices, or either in arbitrary order.</returns>
    private static H263SliceOptions ChooseSlices(SeededRandom random)
    {
        if (Flip(random))
        {
            return default;
        }

        var columns = Flip(random) ? 0 : random.Next(1, MostSliceColumns);
        return new(random.Next(1, MostSliceMacroblocks), columns, Flip(random));
    }

    /// <summary>Checks whether any option needs the extended picture header.</summary>
    /// <param name="options">The options.</param>
    /// <returns>Whether they need it.</returns>
    private static bool RequiresExtendedHeader(in H263EncoderOptions options) =>
        options.UseModifiedQuantization
        || options.UseAlternativeInterCodes
        || options.UseDeblockingFilter
        || options.IntraPrediction != H263IntraPrediction.Disabled
        || options.AdvancedPrediction != H263AdvancedPredictionMode.Disabled
        || options.Slices.MacroblocksPerSlice != 0
        || options.Clock.IsCustom;

    /// <summary>Makes a yes or no choice.</summary>
    /// <param name="random">The source of choices.</param>
    /// <returns>Either answer.</returns>
    private static bool Flip(SeededRandom random) => random.Next(Either) == 0;

    /// <summary>Makes a smooth picture with a little noise that shifts from one picture to the next.</summary>
    /// <param name="size">The picture size.</param>
    /// <param name="seed">The seed of the noise.</param>
    /// <param name="index">The position of the picture in the clip.</param>
    /// <returns>The picture.</returns>
    private static VideoFrame MakePicture(PictureSize size, int seed, int index)
    {
        var frame = new VideoFrame(size.Width, size.Height, index);
        var shift = index * PictureShift;
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                frame.Y[(row * size.Width) + column] = (byte)(((column + shift) * HorizontalSlope) + (row * VerticalSlope));
            }
        }

        for (var offset = 0; offset < frame.U.Length; offset++)
        {
            frame.U[offset] = (byte)(offset + shift);
            frame.V[offset] = (byte)(offset - shift);
        }

        var random = new SeededRandom(seed + index);
        for (var noise = 0; noise < NoiseSamples; noise++)
        {
            frame.Y[random.Next(frame.Y.Length)] = (byte)random.Next(byte.MaxValue + 1);
        }

        return frame;
    }

    /// <summary>Decodes pictures in order with one decoder and checks the outcome of the last one.</summary>
    /// <param name="clip">The clip, for its picture size.</param>
    /// <param name="packets">The packets to decode.</param>
    /// <returns>The outcome; a packet that breaks the decoder's promise gives broken.</returns>
    private static Outcome DecodeAll(EncodedClip clip, List<byte[]> packets)
    {
        using var decoder = Required.Value(VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, clip.Size.Width, clip.Size.Height, default)));
        var outcome = Outcome.Whole;
        foreach (var data in packets)
        {
            outcome = DecodePacket(decoder, data);
            if (outcome == Outcome.Broken)
            {
                return outcome;
            }
        }

        return outcome;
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

    /// <summary>A picture size.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    private readonly record struct PictureSize(int Width, int Height);

    /// <summary>One damaged picture.</summary>
    /// <param name="Seed">The seed that makes the clip.</param>
    /// <param name="Picture">The picture to damage.</param>
    /// <param name="Length">Gives the new length, modulo one more than the picture's length.</param>
    /// <param name="Bit">Gives the bit to flip, modulo the bits of the shortened picture.</param>
    private readonly record struct Mutation(int Seed, int Picture, int Length, int Bit);

    /// <summary>A clip of encoded pictures.</summary>
    /// <param name="Size">The picture size.</param>
    /// <param name="Packets">The encoded pictures.</param>
    private sealed record EncodedClip(PictureSize Size, List<byte[]> Packets);
}
