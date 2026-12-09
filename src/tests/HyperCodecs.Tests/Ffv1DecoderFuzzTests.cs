// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Round-trips random FFV1 pictures of every layout, then damages the configuration and the packet.</summary>
public sealed partial class Ffv1DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 256;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of picture layouts: gray, colour, wide gray and wide colour.</summary>
    private const int Layouts = 4;

    /// <summary>The largest side of a small picture.</summary>
    private const int SmallSide = 40;

    /// <summary>The largest side of a picture that needs more than one slice.</summary>
    private const int LargeSide = 400;

    /// <summary>The share of pictures that are large, as one in this many.</summary>
    private const int LargeOneIn = 16;

    /// <summary>The fewest bits of a wide sample.</summary>
    private const int FewestWideBits = 9;

    /// <summary>The most bits of a wide sample.</summary>
    private const int MostWideBits = 16;

    /// <summary>The layout of an 8 bit picture with luma only.</summary>
    private const int GrayLayout = 0;

    /// <summary>The layout of a picture with luma only and more than 8 bits.</summary>
    private const int WideGrayLayout = 2;

    /// <summary>The planes of a colour picture.</summary>
    private const int ColorPlanes = 3;

    /// <summary>The number of values of a yes or no choice.</summary>
    private const int Either = 2;

    /// <summary>The factor that spreads the horizontal position over the sample range.</summary>
    private const int HorizontalSlope = 7;

    /// <summary>The factor that spreads the vertical position over the sample range.</summary>
    private const int VerticalSlope = 13;

    /// <summary>The one in this many samples that is replaced by noise.</summary>
    private const int NoiseOneIn = 5;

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

    /// <summary>Checks that pictures of every layout decode to the samples that were encoded.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomPicture_GivesTheEncodedSamples()
    {
        Gen.Int[0, int.MaxValue].Sample(
            static seed =>
            {
                var clip = Encode(seed);
                using var decoder = Required.Value(VideoDecoders.Create(clip.Track));
                List<VideoFrame> frames = [];
                decoder.Decode(clip.Packet, frames);
                return frames.Count == 1 && clip.Matches(frames[0]);
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(Encode(0).Packet.Data.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that a damaged packet only ever gives a whole frame or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedPacket_GivesAWholeFrameOrAFormatError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, anyInt, static (seed, length, bit) => new Mutation(seed, length, bit)).Sample(
            mutation =>
            {
                var clip = Encode(mutation.Seed);
                using var decoder = Required.Value(VideoDecoders.Create(clip.Track));
                var outcome = DecodePacket(decoder, Damage(clip.Packet.Data.ToArray(), mutation));
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that a damaged configuration gives no decoder or a format error, and that any decoder it gives copes with the packet.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_DamagedConfiguration_GivesNoDecoderOrAFormatError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, anyInt, static (seed, length, bit) => new Mutation(seed, length, bit)).Sample(
            mutation =>
            {
                var clip = Encode(mutation.Seed);
                var track = clip.Track with { Configuration = Damage(clip.Track.Configuration.ToArray(), mutation) };
                var outcome = DecodeWith(track, clip.Packet.Data.ToArray());
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Makes a clip from a seed.</summary>
    /// <param name="seed">The seed that chooses the layout, size and samples.</param>
    /// <param name="configure">Writes the configuration record to use in place of the encoder's own, given the format.</param>
    /// <returns>The clip.</returns>
    private static EncodedClip Encode(int seed, Func<Ffv1Format, byte[]>? configure = null)
    {
        var random = new SeededRandom(seed);
        var layout = random.Next(Layouts);
        var wide = layout >= Layouts / Either;
        var side = random.Next(LargeOneIn) == 0 ? LargeSide : SmallSide;
        var format = new Ffv1Format(random.Next(1, side), random.Next(1, side), PixelFormatOf(layout))
        {
            Coding = !wide && random.Next(Either) == 0 ? Ffv1Coding.GolombRice : Ffv1Coding.Range,
            BitsPerSample = wide ? random.Next(FewestWideBits, MostWideBits + 1) : VideoFrame.ByteSampleBits,
        };
        var configuration = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(format, configuration, CancellationToken.None);
        var planes = MakePlanes(format, random);
        var packet = new ArrayBufferWriter<byte>();
        WriteFrame(format, planes, packet);
        var media = new MediaPacket();
        packet.WrittenSpan.CopyTo(media.Begin(0, packet.WrittenCount, 0, 0, true));
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, format.Width, format.Height, configure?.Invoke(format) ?? configuration.WrittenSpan.ToArray());
        return new(track, media, format, planes);
    }

    /// <summary>Chooses the pixel format of a layout.</summary>
    /// <param name="layout">The layout number.</param>
    /// <returns>The pixel format.</returns>
    private static Ffv1PixelFormat PixelFormatOf(int layout) => layout switch
    {
        GrayLayout => Ffv1PixelFormat.Gray8,
        WideGrayLayout => Ffv1PixelFormat.Gray16,
        _ => Ffv1PixelFormat.LumaChroma444,
    };

    /// <summary>Makes the planes of a picture: a smooth gradient with noise.</summary>
    /// <param name="format">The picture format.</param>
    /// <param name="random">The source of noise.</param>
    /// <returns>The luma, blue difference and red difference planes, with the chroma planes empty for gray.</returns>
    private static ushort[][] MakePlanes(Ffv1Format format, SeededRandom random)
    {
        var count = format.PixelFormat == Ffv1PixelFormat.LumaChroma444 ? ColorPlanes : 1;
        var mask = (1 << format.BitsPerSample) - 1;
        var planes = new ushort[count][];
        for (var plane = 0; plane < count; plane++)
        {
            planes[plane] = new ushort[format.Width * format.Height];
            for (var index = 0; index < planes[plane].Length; index++)
            {
                var smooth = ((index % format.Width) * HorizontalSlope) + ((index / format.Width) * VerticalSlope) + plane;
                planes[plane][index] = (ushort)((random.Next(NoiseOneIn) == 0 ? random.Next(mask + 1) : smooth) & mask);
            }
        }

        return planes;
    }

    /// <summary>Encodes the planes of a picture.</summary>
    /// <param name="format">The picture format.</param>
    /// <param name="planes">The planes.</param>
    /// <param name="destination">Receives the packet.</param>
    private static void WriteFrame(Ffv1Format format, ushort[][] planes, ArrayBufferWriter<byte> destination)
    {
        var chroma = planes.Length > 1;
        if (format.BitsPerSample > VideoFrame.ByteSampleBits)
        {
            if (chroma)
            {
                Ffv1Encoder.EncodeHighPrecision(format, planes[0], planes[1], planes[2], destination, CancellationToken.None);
                return;
            }

            Ffv1Encoder.EncodeHighPrecision(format, planes[0], destination, CancellationToken.None);
            return;
        }

        if (chroma)
        {
            Ffv1Encoder.Encode(format, ToBytes(planes[0]), ToBytes(planes[1]), ToBytes(planes[2]), destination, CancellationToken.None);
            return;
        }

        Ffv1Encoder.Encode(format, ToBytes(planes[0]), destination, CancellationToken.None);
    }

    /// <summary>Narrows a plane of 8 bit samples.</summary>
    /// <param name="plane">The plane.</param>
    /// <returns>The samples as bytes.</returns>
    private static byte[] ToBytes(ushort[] plane) => [.. plane.Select(static sample => (byte)sample)];

    /// <summary>Makes a decoder for a track, if it can, and decodes one packet with it.</summary>
    /// <param name="track">The video track.</param>
    /// <param name="data">The packet data.</param>
    /// <returns>The outcome; a track that does not make a decoder counts as rejected.</returns>
    private static Outcome DecodeWith(MediaTrack track, byte[] data)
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
            return frames.TrueForAll(static frame => frame.Width > 0 && frame.Height > 0 && (frame.Y.Length == frame.Width * frame.Height || frame.Y16.Length == frame.Width * frame.Height))
                ? Outcome.Whole
                : Outcome.Broken;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return frames.Count == 0 ? Outcome.Rejected : Outcome.Broken;
        }
    }

    /// <summary>Truncates data and flips one bit.</summary>
    /// <param name="data">The data.</param>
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

    /// <summary>One damaged clip.</summary>
    /// <param name="Seed">The seed that makes the clip.</param>
    /// <param name="Length">Gives the new length, modulo one more than the data's length.</param>
    /// <param name="Bit">Gives the bit to flip, modulo the bits of the shortened data.</param>
    private readonly record struct Mutation(int Seed, int Length, int Bit);

    /// <summary>A coded picture with the samples it was made from.</summary>
    /// <param name="Track">The track with the configuration.</param>
    /// <param name="Packet">The coded picture.</param>
    /// <param name="Format">The picture format.</param>
    /// <param name="Planes">The source planes.</param>
    private sealed record EncodedClip(MediaTrack Track, MediaPacket Packet, Ffv1Format Format, ushort[][] Planes)
    {
        /// <summary>Checks that a decoded frame holds the source samples.</summary>
        /// <param name="frame">The decoded frame.</param>
        /// <returns>Whether the frame matches.</returns>
        internal bool Matches(VideoFrame frame)
        {
            var wide = Format.BitsPerSample > VideoFrame.ByteSampleBits;
            return Planes[0].AsSpan().SequenceEqual(wide ? frame.Y16 : [.. frame.Y.Select(static sample => (ushort)sample)]);
        }
    }
}
