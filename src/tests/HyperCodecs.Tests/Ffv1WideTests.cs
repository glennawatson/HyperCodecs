// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Video;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Checks native FFV1 sample precision, damage handling and display conversion.</summary>
public sealed class Ffv1WideTests
{
    /// <summary>The lowest supported high-precision sample depth.</summary>
    private const int Minimum = 9;

    /// <summary>A reproducible sequence of geometries and sample depths.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Varies depth, plane arrangement, row tails and high and low sample bits.</summary>
    /// <param name="cancellationToken">Cancels the test and codec operations.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Decode_GeneratedHighPrecisionPackets_PreservesEveryBit(CancellationToken cancellationToken)
    {
        const int MaximumEdge = 73;
        const int Cases = 128;
        return Gen.Select(Gen.Int[1, MaximumEdge], Gen.Int[1, MaximumEdge], Gen.Int[Minimum, Ffv1WideSamples.MaximumBits], Gen.Bool, MakeFormat)
            .SampleAsync(format => CheckRoundTripAsync(format, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Verifies source rows beyond the wide slice limit and the reuse of native plane storage.</summary>
    /// <param name="cancellationToken">Cancels the test and codec operations.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Decode_MultipleHighPrecisionSlices_RecyclesNativePlanes(CancellationToken cancellationToken)
    {
        const int Width = Ffv1SliceGrid.MaximumWideSliceEdge + 1;
        const int Height = 17;
        return CheckRoundTripAsync(MakeFormat(Width, Height, Ffv1WideSamples.MaximumBits, true), cancellationToken);
    }

    /// <summary>Keeps the old byte format valid when initialized without calling the positional constructor.</summary>
    /// <param name="cancellationToken">Cancels the configuration writer.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task WriteConfiguration_DefaultFormatWithDimensions_UsesByteSamples(CancellationToken cancellationToken)
    {
        var format = default(Ffv1Format) with { Width = 1, Height = 1 };
        var output = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(format, output, cancellationToken);
        var configuration = Ffv1ConfigurationReader.Read(output.WrittenSpan, format.Width, format.Height);
        await Assert.That(configuration.BitsPerSample).IsEqualTo(VideoFrame.ByteSampleBits);
        await Assert.That(format).IsEqualTo(new(1, 1, Ffv1PixelFormat.Gray8) { BitsPerSample = VideoFrame.ByteSampleBits });
    }

    /// <summary>Rejects input outside the declared precision without writing to the destination.</summary>
    /// <param name="cancellationToken">Cancels the test and codec operations.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_SamplesOutsidePrecision_DoesNotWrite(CancellationToken cancellationToken)
    {
        const int OutsideRange = 1 << Minimum;
        var format = MakeFormat(1, 1, Minimum, true);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Ffv1Encoder.EncodeHighPrecision(format, [0], [OutsideRange], [0], writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Ffv1Encoder.EncodeHighPrecision(format, [0], [0], [OutsideRange], writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Ffv1Encoder.Encode(format, [0], [0], [0], writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Ffv1Encoder.WriteConfiguration(format with { Coding = Ffv1Coding.GolombRice }, writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects short range data even if its enclosing slice checksum is valid.</summary>
    /// <param name="cancellationToken">Cancels the test and codec operations.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_TruncatedWideSymbolsWithValidCyclicRedundancyCheck_RejectsPacket(CancellationToken cancellationToken)
    {
        const int Size = 21;
        const int FooterSize = sizeof(uint) + sizeof(uint);
        const int FooterShift = 8;
        var format = MakeFormat(Size, Size, Ffv1WideSamples.MaximumBits, false);
        using var decoder = CreateDecoder(format, cancellationToken);
        var writer = new ArrayBufferWriter<byte>();
        Ffv1Encoder.EncodeHighPrecision(format, MakePlane(format, 0), writer, cancellationToken);
        var packet = new MediaPacket();
        var payload = writer.WrittenCount >> 1;
        var bytes = packet.Begin(0, payload + FooterSize, 0, 0, true);
        writer.WrittenSpan[..payload].CopyTo(bytes);
        BinaryPrimitives.WriteUInt32BigEndian(bytes[payload..], (uint)payload << FooterShift);
        BinaryPrimitives.WriteUInt32BigEndian(bytes[^sizeof(uint)..], Ffv1Parity.Append(bytes[..^sizeof(uint)], 0));
        List<VideoFrame> frames = [];
        await Assert.That(() => decoder.Decode(packet, frames, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(frames.Count).IsEqualTo(0);
    }

    /// <summary>Converts and resizes high-precision frames in both horizontal chroma layouts.</summary>
    /// <param name="chromaShift">The horizontal subsampling of the input.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task ToBlueGreenRedAlpha_HighPrecisionFrame_ConvertsUsingMostSignificantBits(int chromaShift)
    {
        const int Width = 71;
        const int Height = 5;
        const int Smaller = 3;
        const byte Gray = 224;
        const byte Centre = 128;
        const int DownShift = Ffv1WideSamples.MaximumBits - VideoFrame.ByteSampleBits;
        var wide = new VideoFrame(Width, Height, 0, chromaShift, 1, Ffv1WideSamples.MaximumBits);
        var bytes = new VideoFrame(Width, Height, 0, chromaShift, 1);
        wide.Y16.AsSpan().Fill((Gray << DownShift) + 1);
        wide.U16.AsSpan().Fill((Centre << DownShift) + 1);
        wide.V16.AsSpan().Fill((Centre << DownShift) + 1);
        bytes.Y.AsSpan().Fill(Gray);
        bytes.U.AsSpan().Fill(Centre);
        bytes.V.AsSpan().Fill(Centre);

        var matrix = ColorMatrix.For(Height);
        var expected = new byte[Width * Height * sizeof(int)];
        var actual = new byte[expected.Length];
        LumaChromaConverter.ToBlueGreenRedAlpha(bytes, matrix, expected);
        LumaChromaConverter.ToBlueGreenRedAlpha(wide, matrix, actual);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(() => LumaChromaConverter.ToBlueGreenRedAlpha(wide, matrix, [])).Throws<ArgumentOutOfRangeException>();

        var scaler = new VideoScaler(Smaller, Smaller);
        var scaledWide = new byte[scaler.ByteCount];
        var scaledBytes = new byte[scaler.ByteCount];
        scaler.Scale(wide, scaledWide);
        scaler.Scale(bytes, scaledBytes);
        await Assert.That(scaledWide.AsSpan().SequenceEqual(scaledBytes)).IsTrue();
    }

    /// <summary>Checks half-size SIMD resizing against direct averaging at the precision limit.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task ResampleWide_HalfSize_MatchesNativeAveragesAndLeavesExtraCapacity()
    {
        const int Width = 74;
        const int Height = 6;
        const int Downshift = Ffv1WideSamples.MaximumBits - VideoFrame.ByteSampleBits;
        const int Half = 2;
        const int Area = Half * Half;
        const int TargetWidth = Width / Half;
        const int TargetHeight = Height / Half;
        var format = MakeFormat(Width, Height, Ffv1WideSamples.MaximumBits, false);
        var source = MakePlane(format, 0);
        source[0] = ushort.MaxValue;
        source[1] = ushort.MaxValue;
        source[Width] = ushort.MaxValue;
        source[Width + 1] = ushort.MaxValue;
        var resampler = new PlaneResampler(Width, Height, TargetWidth, TargetHeight);
        var actual = new byte[(TargetWidth * TargetHeight) + 1];
        actual[^1] = byte.MaxValue;
        resampler.ResampleWide(source, actual, Downshift);
        var expected = new byte[actual.Length - 1];
        for (var row = 0; row < TargetHeight; row++)
        {
            for (var x = 0; x < TargetWidth; x++)
            {
                var offset = ((row * Width) + x) * Half;
                var average = (source[offset] + source[offset + 1] + source[offset + Width] + source[offset + Width + 1] + Half) / Area;
                expected[(row * TargetWidth) + x] = (byte)(average >> Downshift);
            }
        }

        await Assert.That(actual.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
        await Assert.That(actual[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Builds a stream format for either grayscale or color.</summary>
    /// <param name="width">The width of the image.</param>
    /// <param name="height">The height of the image.</param>
    /// <param name="bits">The sample depth.</param>
    /// <param name="chroma">Whether to code the color difference planes.</param>
    /// <returns>The format shared by the configuration and packet.</returns>
    private static Ffv1Format MakeFormat(int width, int height, int bits, bool chroma) =>
        new(width, height, chroma ? Ffv1PixelFormat.LumaChroma444 : Ffv1PixelFormat.Gray16) { BitsPerSample = bits };

    /// <summary>Writes and reads one frame and compares the native planes.</summary>
    /// <param name="format">The coded format to exercise.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task CheckRoundTripAsync(Ffv1Format format, CancellationToken cancellationToken)
    {
        var y = MakePlane(format, 0);
        var chroma = format.PixelFormat == Ffv1PixelFormat.LumaChroma444;
        var chromaBlue = chroma ? MakePlane(format, 1) : [];
        var chromaRed = chroma ? MakePlane(format, -1) : [];
        var writer = new ArrayBufferWriter<byte>();
        if (chroma)
        {
            Ffv1Encoder.EncodeHighPrecision(format, y, chromaBlue, chromaRed, writer, cancellationToken);
        }
        else
        {
            Ffv1Encoder.EncodeHighPrecision(format, y, writer, cancellationToken);
        }

        using var decoder = CreateDecoder(format, cancellationToken);
        var packet = new MediaPacket();
        writer.WrittenSpan.CopyTo(packet.Begin(0, writer.WrittenCount, 0, 0, true));
        List<VideoFrame> frames = [];
        decoder.Decode(packet, frames, cancellationToken);
        var frame = frames[0];
        await Assert.That(frame.BitsPerSample).IsEqualTo(format.BitsPerSample);
        await Assert.That(frame.Y.Length).IsEqualTo(0);
        await Assert.That(frame.Y16.AsSpan().SequenceEqual(y)).IsTrue();
        await CheckChromaAsync(frame, chroma, chromaBlue, chromaRed);
        frames.Clear();
        decoder.Recycle(frame);
        decoder.Decode(packet, frames, cancellationToken);
        await Assert.That(ReferenceEquals(frames[0], frame)).IsTrue();
    }

    /// <summary>Verifies the encoded chroma or the synthesized neutral display samples.</summary>
    /// <param name="frame">The decoded frame.</param>
    /// <param name="chroma">Whether both chroma planes were present.</param>
    /// <param name="chromaBlue">The expected blue-difference samples.</param>
    /// <param name="chromaRed">The expected red-difference samples.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task CheckChromaAsync(VideoFrame frame, bool chroma, ushort[] chromaBlue, ushort[] chromaRed)
    {
        if (chroma)
        {
            await Assert.That(frame.U16.AsSpan().SequenceEqual(chromaBlue)).IsTrue();
            await Assert.That(frame.V16.AsSpan().SequenceEqual(chromaRed)).IsTrue();
            return;
        }

        var centre = (ushort)(1 << (frame.BitsPerSample - 1));
        await Assert.That(frame.U16.AsSpan().ContainsAnyExcept(centre)).IsFalse();
        await Assert.That(frame.V16.AsSpan().ContainsAnyExcept(centre)).IsFalse();
    }

    /// <summary>Builds the decoder through its track configuration entry point.</summary>
    /// <param name="format">The frame format.</param>
    /// <param name="cancellationToken">Cancels the configuration write.</param>
    /// <returns>The decoder for the written configuration.</returns>
    /// <exception cref="InvalidDataException">The generated configuration was not accepted.</exception>
    private static Ffv1Decoder CreateDecoder(Ffv1Format format, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(format, writer, cancellationToken);
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, format.Width, format.Height, writer.WrittenMemory);
        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The high-precision FFV1 track did not open.");
    }

    /// <summary>Builds a deterministic plane with unpredictable gradients and maximum-precision samples.</summary>
    /// <param name="format">The dimensions and sample precision.</param>
    /// <param name="offset">Distinguishes each component.</param>
    /// <returns>The native samples.</returns>
    private static ushort[] MakePlane(Ffv1Format format, int offset)
    {
        var plane = new ushort[format.Width * format.Height];
        var random = new SeededRandom(plane.Length + offset);
        var mask = (1 << format.BitsPerSample) - 1;
        for (var row = 0; row < format.Height; row++)
        {
            var start = row * format.Width;
            var samples = plane.AsSpan(start, format.Width);
            if ((row & 1) != 0)
            {
                plane.AsSpan(start - format.Width, format.Width).CopyTo(samples);
                continue;
            }

            for (var sample = 0; sample < samples.Length; sample++)
            {
                samples[sample] = (ushort)random.Next(mask + 1);
            }
        }

        plane[0] = (ushort)((mask + 1) >> 1);
        return plane;
    }
}
