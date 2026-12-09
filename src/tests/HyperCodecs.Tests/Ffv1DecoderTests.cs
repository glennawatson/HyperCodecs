// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Matroska;
using HyperCodecs.Video;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Verifies FFV1 playback, native planes and damage handling.</summary>
public sealed partial class Ffv1DecoderTests
{
    /// <summary>The plane count in a YCbCr frame.</summary>
    private const int ColorPlanes = 3;

    /// <summary>The maximum dimension in the generated frames.</summary>
    private const int FuzzEdge = 69;

    /// <summary>A deterministic sequence of image geometry and sample cases.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>The diagnostic when a known FFV1 fixture cannot open.</summary>
    private const string TrackOpenError = "The FFV1 track did not open.";

    /// <summary>Reads packets from the normal Matroska and video decoder entry points.</summary>
    /// <param name="chroma">Whether to write the two chroma planes.</param>
    /// <param name="cancellationToken">Cancels the codec calls.</param>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The generated track cannot be opened.</exception>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_MatroskaTrack_PreservesSourcePlanes(bool chroma, CancellationToken cancellationToken)
    {
        const int Width = 531;
        const int Height = 35;
        var fixture = Create(Width, Height, chroma, Ffv1Coding.Range, cancellationToken);
        var matroska = new ArrayBufferWriter<byte>();
        var track = new MatroskaVideoTrack(MatroskaVideoCodec.Ffv1, Width, Height, fixture.Configuration, TimeSpan.Zero);
        MatroskaVideoEncoder.Encode(track, [new(fixture.Packet, TimeSpan.Zero, true)], matroska, cancellationToken);
        await using var stream = new MemoryStream(matroska.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidDataException("The generated Matroska could not be opened.");
        var videoTrack = container.Tracks[0];
        using var decoder = VideoDecoders.Create(videoTrack) ?? throw new InvalidDataException(TrackOpenError);
        var packet = new MediaPacket();
        await Assert.That(VideoDecoders.ReorderDepth(videoTrack)).IsEqualTo(0);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await CheckDecodedAsync(decoder, packet, fixture, chroma);
    }

    /// <summary>Varies small slice geometries and samples in both supported writer layouts.</summary>
    /// <param name="coding">The entropy coder under test.</param>
    /// <param name="cancellationToken">Cancels frame encoding.</param>
    /// <returns>The pending generated test.</returns>
    [Test]
    [Arguments(Ffv1Coding.Range)]
    [Arguments(Ffv1Coding.GolombRice)]
    public Task Decode_GeneratedPackets_PreservesNativeSamples(Ffv1Coding coding, CancellationToken cancellationToken)
    {
        const int Cases = 96;
        return Gen.Select(Gen.Int[1, FuzzEdge], Gen.Int[1, FuzzEdge], Gen.Bool, static (width, height, chroma) => new GeneratedLayout(width, height, chroma))
            .SampleAsync(layout => CheckGeneratedAsync(layout, coding, cancellationToken), seed: FuzzSeed, iter: Cases, threads: 1);
    }

    /// <summary>Rejects a damaged slice before emitting a frame and can resume at the next keyframe.</summary>
    /// <param name="cancellationToken">Cancels the codec calls.</param>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The generated track cannot be opened.</exception>
    [Test]
    public async Task Decode_BadSliceParity_DoesNotPublishPartialPicture(CancellationToken cancellationToken)
    {
        const int Size = 15;
        var fixture = Create(Size, Size, chroma: true, Ffv1Coding.Range, cancellationToken);
        using var decoder = Ffv1Decoder.Create(Track(fixture, Size, Size)) ?? throw new InvalidDataException(TrackOpenError);
        var packet = new MediaPacket();
        var data = packet.Begin(0, fixture.Packet.Length, 0, 0, true);
        fixture.Packet.CopyTo(data);
        data[0] ^= 1;
        var output = new List<VideoFrame>();
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
        await CheckDecodedAsync(decoder, MakePacket(fixture), fixture, chroma: true);
    }

    /// <summary>Rejects truncated sample data even when the slice footer is consistent.</summary>
    /// <param name="coding">The sample entropy coder.</param>
    /// <param name="cancellationToken">Cancels the codec calls.</param>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The generated track cannot be opened.</exception>
    [Test]
    [Arguments(Ffv1Coding.Range)]
    [Arguments(Ffv1Coding.GolombRice)]
    public async Task Decode_ShortPayloadWithValidParity_RejectsPacket(Ffv1Coding coding, CancellationToken cancellationToken)
    {
        const int Size = 17;
        const int FooterSize = sizeof(uint) + sizeof(uint);
        const int LengthShift = 8;
        var fixture = Create(Size, Size, chroma: true, coding, cancellationToken);
        using var decoder = Ffv1Decoder.Create(Track(fixture, Size, Size)) ?? throw new InvalidDataException(TrackOpenError);
        var packet = new MediaPacket();
        var payload = fixture.Packet.Length >> 1;
        var bytes = packet.Begin(0, payload + FooterSize, 0, 0, true);
        fixture.Packet.AsSpan(0, payload).CopyTo(bytes);
        BinaryPrimitives.WriteUInt32BigEndian(bytes[payload..], (uint)payload << LengthShift);
        BinaryPrimitives.WriteUInt32BigEndian(bytes[^sizeof(uint)..], Ffv1Parity.Append(bytes[..^sizeof(uint)], 0));
        var output = new List<VideoFrame>();
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Decodes the normal and escape examples from RFC 9043 §3.8.2.1.3.</summary>
    /// <param name="order">The Rice suffix width.</param>
    /// <param name="encoded">The code with trailing padding, written in hexadecimal.</param>
    /// <param name="expected">The folded value indicated by the code.</param>
    /// <param name="consumed">The actual coded length before padding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(0, "80", 0, 1)]
    [Arguments(0, "20", 2, 3)]
    [Arguments(2, "C0", 2, 3)]
    [Arguments(2, "50", 5, 4)]
    [Arguments(2, "000800", 139, 20)]
    public async Task ReadRiceCode_RfcExamples_DecodesExactBits(int order, string encoded, int expected, int consumed)
    {
        var bits = new MostSignificantBitReader(Convert.FromHexString(encoded));
        var result = Ffv1RiceDecoder.ReadFolded(ref bits, order);
        var actualCount = bits.BitPosition;
        await Assert.That(result).IsEqualTo(expected);
        await Assert.That(actualCount).IsEqualTo((long)consumed);
    }

    /// <summary>Checks long runs spanning multiple possible run indexes, ending both at the row edge and at a differing sample.</summary>
    /// <param name="cancellationToken">Cancels the codec calls.</param>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The configuration did not open.</exception>
    [Test]
    public async Task Decode_RiceLongRuns_ReconstructsConstantAndChangedSamples(CancellationToken cancellationToken)
    {
        const int Width = 449;
        const int Height = 60;
        const byte Middle = 128;
        var samples = new byte[Width * Height];
        samples.AsSpan(1, Width - 1).Fill(Middle);
        samples.AsSpan(Width + 1).Fill(Middle);
        var fixture = Encode(new(Width, Height, Ffv1PixelFormat.Gray8) { Coding = Ffv1Coding.GolombRice }, samples, cancellationToken);
        using var decoder = Ffv1Decoder.Create(Track(fixture, Width, Height)) ?? throw new InvalidDataException(TrackOpenError);
        await CheckDecodedAsync(decoder, MakePacket(fixture), fixture, chroma: false);
    }

    /// <summary>Decodes an independently generated Rice sequence and checks recovery at a keyframe after reset.</summary>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The reference configuration could not be opened.</exception>
    [Test]
    public async Task Decode_RiceInterframePackets_RequireAndReuseAdaptiveState()
    {
        const int Width = 7;
        const int Height = 3;
        const string Configuration = "562B83C6010BF28583A7C1E2DA50327831AC3060C5796A53EC78E7C254AFD66F5F8EF760C73E07DEA89B";
        string[] encoded =
        [
            "FC289199190ABEDAA5EAB800000B00159211FF",
            "7CA81B6DAFF555CAAA8000000A008038DDD8",
            "7CA8037565AAAFAAB0000009002C950D68",
            "FC280011936AC55F6D52F55C00000C00E2C7D2DE",
        ];

        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, Width, Height, Convert.FromHexString(Configuration));
        using var decoder = Ffv1Decoder.Create(track) ?? throw new InvalidDataException(TrackOpenError);
        var packet = new MediaPacket();
        var output = new List<VideoFrame>();
        for (var index = 0; index < encoded.Length; index++)
        {
            var key = index == 0 || index == encoded.Length - 1;
            var data = Convert.FromHexString(encoded[index]);
            data.CopyTo(packet.Begin(0, data.Length, index, 0, key));
            decoder.Decode(packet, output);
            var matches = MatchesReference(output[0].Y, index);
            await Assert.That(matches).IsTrue();
            await Assert.That(output[0].Time).IsEqualTo((double)index);
            decoder.Recycle(output[0]);
            output.Clear();
        }

        decoder.Reset();
        var dependent = Convert.FromHexString(encoded[1]);
        dependent.CopyTo(packet.Begin(0, dependent.Length, 0, 0, false));
        await Assert.That(() => decoder.Decode(packet, output)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Converts every full-resolution chroma sample at its own pixel, including a vector tail.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ToBlueGreenRedAlpha_FullChromaUsesEachPixel()
    {
        const int Width = 11;
        const int Height = 3;
        var frame = new VideoFrame(Width, Height, 0, horizontalShift: 0, verticalShift: 0);
        var random = new SeededRandom(Width);
        random.NextBytes(frame.Y);
        random.NextBytes(frame.U);
        random.NextBytes(frame.V);
        var matrix = ColorMatrix.For(Height);
        var expected = new int[Width * Height];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = LumaChromaConverter.Pixel(frame.Y[index], frame.U[index], frame.V[index], matrix);
        }

        var bytes = new byte[expected.Length * sizeof(int)];
        LumaChromaConverter.ToBlueGreenRedAlpha(frame, matrix, bytes);
        var actual = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(bytes);
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Reuses a scaler across equal-sized input frames with different chroma layouts.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Scale_SamplingChangesWithoutSizeChange_RebuildsPlan()
    {
        const int SourceWidth = 13;
        const int SourceHeight = 9;
        const int TargetWidth = 7;
        const int TargetHeight = 5;
        var full = new VideoFrame(SourceWidth, SourceHeight, 0, horizontalShift: 0, verticalShift: 0);
        var half = new VideoFrame(SourceWidth, SourceHeight, 0);
        var random = new SeededRandom(SourceHeight);
        random.NextBytes(full.Y);
        random.NextBytes(full.U);
        random.NextBytes(full.V);
        random.NextBytes(half.Y);
        random.NextBytes(half.U);
        random.NextBytes(half.V);

        var scaler = new VideoScaler(TargetWidth, TargetHeight);
        var other = new VideoScaler(TargetWidth, TargetHeight);
        var fullOutput = new byte[scaler.ByteCount];
        var halfOutput = new byte[scaler.ByteCount];
        var reusedOutput = new byte[scaler.ByteCount];
        scaler.Scale(full, fullOutput);
        other.Scale(half, halfOutput);
        scaler.Scale(half, reusedOutput);
        await Assert.That(reusedOutput.AsSpan().SequenceEqual(halfOutput)).IsTrue();
        scaler.Scale(full, reusedOutput);
        await Assert.That(reusedOutput.AsSpan().SequenceEqual(fullOutput)).IsTrue();
    }

    /// <summary>Runs one synthesized frame through a reusable decoder.</summary>
    /// <param name="layout">The generated frame geometry.</param>
    /// <param name="coding">The entropy coder used by the fixture.</param>
    /// <param name="cancellationToken">Cancels frame encoding.</param>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The generated configuration did not open.</exception>
    private static async Task CheckGeneratedAsync(GeneratedLayout layout, Ffv1Coding coding, CancellationToken cancellationToken)
    {
        var (width, height, chroma) = layout;
        var fixture = Create(width, height, chroma, coding, cancellationToken);
        using var decoder = Ffv1Decoder.Create(Track(fixture, width, height)) ?? throw new InvalidDataException("The generated configuration did not open.");
        await CheckDecodedAsync(decoder, MakePacket(fixture), fixture, chroma);
    }

    /// <summary>Checks the output planes and returns the picture to the decoder.</summary>
    /// <param name="decoder">The reader for the generated packet.</param>
    /// <param name="packet">The keyframe to decode.</param>
    /// <param name="fixture">The original image samples.</param>
    /// <param name="chroma">Whether the packet contains colour.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task CheckDecodedAsync(VideoDecoder decoder, MediaPacket packet, Fixture fixture, bool chroma)
    {
        const byte NeutralChroma = 128;
        var output = new List<VideoFrame>(1);
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(1);
        var frame = output[0];
        var length = frame.Y.Length;
        var y = frame.Y.AsSpan().SequenceEqual(fixture.Samples.AsSpan(0, length));
        var correctColor = chroma
            ? frame.U.AsSpan().SequenceEqual(fixture.Samples.AsSpan(length, length)) && frame.V.AsSpan().SequenceEqual(fixture.Samples.AsSpan(^length))
            : !frame.U.AsSpan().ContainsAnyExcept(NeutralChroma) && !frame.V.AsSpan().ContainsAnyExcept(NeutralChroma);
        await Assert.That(y).IsTrue();
        await Assert.That(correctColor).IsTrue();
        decoder.Recycle(frame);
    }

    /// <summary>Generates one FFV1 configuration and keyframe with deterministic byte samples.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="chroma">Whether the frame has full chroma.</param>
    /// <param name="coding">The entropy coder to use.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The bytes and original sample planes.</returns>
    private static Fixture Create(int width, int height, bool chroma, Ffv1Coding coding, CancellationToken cancellationToken)
    {
        var format = new Ffv1Format(width, height, chroma ? Ffv1PixelFormat.LumaChroma444 : Ffv1PixelFormat.Gray8) { Coding = coding };
        var area = width * height;
        var samples = new byte[area * (chroma ? ColorPlanes : 1)];
        var random = new SeededRandom(area);
        random.NextBytes(samples);
        return Encode(format, samples, cancellationToken);
    }

    /// <summary>Encodes known PCM planes for decoder verification.</summary>
    /// <param name="format">The frame size, layout and coder.</param>
    /// <param name="samples">The contiguous byte planes.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The encoded fixture and original sample bytes.</returns>
    private static Fixture Encode(Ffv1Format format, byte[] samples, CancellationToken cancellationToken)
    {
        var configuration = new ArrayBufferWriter<byte>();
        var packet = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(format, configuration, cancellationToken);
        if (format.PixelFormat == Ffv1PixelFormat.LumaChroma444)
        {
            var area = format.Width * format.Height;
            Ffv1Encoder.Encode(format, samples.AsSpan(0, area), samples.AsSpan(area, area), samples.AsSpan(^area), packet, cancellationToken);
        }
        else
        {
            Ffv1Encoder.Encode(format, samples, packet, cancellationToken);
        }

        return new(configuration.WrittenSpan.ToArray(), packet.WrittenSpan.ToArray(), samples);
    }

    /// <summary>Describes the coded packet's configuration.</summary>
    /// <param name="fixture">The configuration and encoded keyframe.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>The FFV1 track.</returns>
    private static MediaTrack Track(Fixture fixture, int width, int height) =>
        new(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, width, height, fixture.Configuration);

    /// <summary>Makes the packet used to call the decoder.</summary>
    /// <param name="fixture">The encoded keyframe.</param>
    /// <returns>The filled packet.</returns>
    private static MediaPacket MakePacket(Fixture fixture)
    {
        var packet = new MediaPacket();
        fixture.Packet.CopyTo(packet.Begin(0, fixture.Packet.Length, 0, 0, true));
        return packet;
    }

    /// <summary>Checks the generated 7 by 3 source gradient of the independent Rice packets.</summary>
    /// <param name="pixels">The reconstructed luma plane.</param>
    /// <param name="frame">The frame index in the source sequence.</param>
    /// <returns>Whether all reconstructed samples match the original gradient.</returns>
    private static bool MatchesReference(ReadOnlySpan<byte> pixels, int frame)
    {
        const int Width = 7;
        const int Height = 3;
        const int HorizontalStep = 3;
        const int VerticalStep = 5;
        const int FrameStep = 7;
        for (var index = 0; index < Width * Height; index++)
        {
            var expected = (HorizontalStep * (index % Width)) + (VerticalStep * (index / Width)) + (FrameStep * frame);
            if (pixels[index] != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>One frame geometry selected by the property test.</summary>
    /// <param name="Width">The frame width.</param>
    /// <param name="Height">The frame height.</param>
    /// <param name="Chroma">Whether the frame has chroma.</param>
    private readonly record struct GeneratedLayout(int Width, int Height, bool Chroma);

    /// <summary>A complete FFV1 keyframe and its source samples.</summary>
    /// <param name="Configuration">The stream configuration.</param>
    /// <param name="Packet">The encoded keyframe.</param>
    /// <param name="Samples">The uncompressed planes.</param>
    private sealed record Fixture(byte[] Configuration, byte[] Packet, byte[] Samples);
}
