// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using CsCheck;
using HyperCodecs.Video;

namespace HyperCodecs.Tests;

/// <summary>Checks YUV4MPEG2 stream syntax, frame boundaries, and raw plane preservation.</summary>
public sealed partial class Yuv4Mpeg2EncoderTests
{
    /// <summary>Checks 4:2:0 output, including exact non-integer timing and Cb/Cr order.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_Progressive420WithFractionalTiming_ProducesExactBytes(CancellationToken cancellationToken)
    {
        const int Edge = 2;
        const int FrameRateNumerator = 30_000;
        const int FrameRateDenominator = 1_001;
        const int AspectNumerator = 16;
        const int AspectDenominator = 15;
        var format = new Yuv4Mpeg2Format(
            Edge,
            Edge,
            Yuv4Mpeg2Chroma.Yuv420Mpeg2,
            Yuv4Mpeg2Interlace.Progressive,
            new(FrameRateNumerator, FrameRateDenominator),
            new(AspectNumerator, AspectDenominator));
        var output = new ArrayBufferWriter<byte>();
        Yuv4Mpeg2Encoder.Encode(format, new("ABCD"u8, "E"u8, "F"u8), output, cancellationToken);

        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan))
            .IsEqualTo("YUV4MPEG2 W2 H2 F30000:1001 Ip A16:15 C420mpeg2\nFRAME\nABCDEF");
    }

    /// <summary>Checks that each supported chroma mode preserves exact, independently sized planes.</summary>
    /// <param name="chroma">The chroma mode to encode.</param>
    /// <param name="tag">The normative chroma token.</param>
    /// <param name="chromaLength">The byte length of each chroma plane for the 4×4 frame.</param>
    /// <param name="alphaLength">The byte length of the optional alpha plane.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Yuv4Mpeg2Chroma.Yuv420Jpeg, "420jpeg", 4, 0)]
    [Arguments(Yuv4Mpeg2Chroma.Yuv420Mpeg2, "420mpeg2", 4, 0)]
    [Arguments(Yuv4Mpeg2Chroma.Yuv420PalDv, "420paldv", 4, 0)]
    [Arguments(Yuv4Mpeg2Chroma.Yuv411, "411", 4, 0)]
    [Arguments(Yuv4Mpeg2Chroma.Yuv422, "422", 8, 0)]
    [Arguments(Yuv4Mpeg2Chroma.Yuv444, "444", 16, 0)]
    [Arguments(Yuv4Mpeg2Chroma.Yuv444Alpha, "444alpha", 16, 16)]
    [Arguments(Yuv4Mpeg2Chroma.Monochrome, "mono", 0, 0)]
    public async Task Encode_DeclaredChroma_WritesExactPlaneGeometry(
        Yuv4Mpeg2Chroma chroma,
        string tag,
        int chromaLength,
        int alphaLength,
        CancellationToken cancellationToken)
    {
        const int Edge = 4;
        var format = new Yuv4Mpeg2Format(Edge, Edge, chroma, Yuv4Mpeg2Interlace.Progressive, default, default);
        var output = new ArrayBufferWriter<byte>();
        Yuv4Mpeg2Encoder.Encode(format, new(new byte[Edge * Edge], new byte[chromaLength], new byte[chromaLength], new byte[alphaLength]), output, cancellationToken);

        var header = $"YUV4MPEG2 W4 H4 F0:0 Ip A0:0 C{tag}\nFRAME\n";
        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan[..header.Length])).IsEqualTo(header);
        await Assert.That(output.WrittenCount).IsEqualTo(header.Length + (Edge * Edge) + chromaLength + chromaLength + alphaLength);
    }

    /// <summary>Checks that multiple frames have separate markers and keep alpha after chroma.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteFrame_TwoFramesWithAlpha_PreserveBoundaries(CancellationToken cancellationToken)
    {
        const int Height = 2;
        var format = new Yuv4Mpeg2Format(1, Height, Yuv4Mpeg2Chroma.Yuv444Alpha, Yuv4Mpeg2Interlace.BottomFieldFirst, default, default);
        var output = new ArrayBufferWriter<byte>();
        Yuv4Mpeg2Encoder.WriteHeader(format, output, cancellationToken);
        Yuv4Mpeg2Encoder.WriteFrame(format, new("AB"u8, "CD"u8, "EF"u8, "GH"u8), output, cancellationToken);
        Yuv4Mpeg2Encoder.WriteFrame(format, new("IJ"u8, "KL"u8, "MN"u8, "OP"u8), output, cancellationToken);

        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan))
            .IsEqualTo("YUV4MPEG2 W1 H2 F0:0 Ib A0:0 C444alpha\nFRAME\nABCDEFGHFRAME\nIJKLMNOP");
    }

    /// <summary>Checks that luma samples spanning more than one write chunk keep their order.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteFrame_LargeMonochromePlane_PreservesEveryByte(CancellationToken cancellationToken)
    {
        const int Width = 257;
        const int Height = 256;
        const int Seed = 0x59344D;
        const string Header = "YUV4MPEG2 W257 H256 F0:0 It A0:0 Cmono\nFRAME\n";
        var format = new Yuv4Mpeg2Format(Width, Height, Yuv4Mpeg2Chroma.Monochrome, Yuv4Mpeg2Interlace.TopFieldFirst, default, default);
        var pixels = new byte[Width * Height];
        new SeededRandom(Seed).NextBytes(pixels);
        var output = new ArrayBufferWriter<byte>();
        Yuv4Mpeg2Encoder.WriteHeader(format, output, cancellationToken);
        Yuv4Mpeg2Encoder.WriteFrame(format, new(pixels, [], []), output, cancellationToken);

        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan[..Header.Length])).IsEqualTo(Header);
        await Assert.That(output.WrittenSpan[Header.Length..].SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks that a malformed input cannot append a partial stream or frame header.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_InvalidInputs_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        const int LumaEdge = 2;
        const int MisalignedWidth = 3;
        var format = new Yuv4Mpeg2Format(LumaEdge, LumaEdge, Yuv4Mpeg2Chroma.Yuv420Jpeg, Yuv4Mpeg2Interlace.Progressive, default, default);
        var output = new ArrayBufferWriter<byte>();

        await Assert.That(() => Yuv4Mpeg2Encoder.Encode(format, new("ABCD"u8, "E"u8, ""u8), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Yuv4Mpeg2Encoder.WriteHeader(format with { Width = MisalignedWidth }, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Yuv4Mpeg2Encoder.WriteHeader(format with { Interlace = Yuv4Mpeg2Interlace.TopFieldFirst }, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Yuv4Mpeg2Encoder.WriteHeader(format with { FrameRate = new(1, 0) }, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that pre-cancellation prevents writes to the caller's buffer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var format = new Yuv4Mpeg2Format(1, 1, Yuv4Mpeg2Chroma.Monochrome, Yuv4Mpeg2Interlace.Unknown, default, default);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => Yuv4Mpeg2Encoder.Encode(format, new("A"u8, [], []), output, new(canceled: true)))
            .Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks seeded 4:2:0 frame dimensions and arbitrary byte values including LF and NUL.</summary>
    /// <param name="cancellationToken">Cancels sampling and encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedPlanarBytes_RoundtripsPayload(CancellationToken cancellationToken)
    {
        const int SampleCount = 120;
        const int MaximumChromaWidth = 65;
        const int MaximumChromaHeight = 33;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumChromaWidth], Gen.Int[1, MaximumChromaHeight], static (width, height) => new ChromaSize(width, height));
        var frames = sizes.SelectMany(static size => Gen.Byte.Array[size.Bytes].Select(bytes => new FrameSample(size, bytes)));
        await frames.SampleAsync(sample => CheckEncodedPayloadAsync(sample, cancellationToken), seed: Seed, iter: SampleCount, threads: 1);
    }

    /// <summary>Checks a generated stream against the specification's ASCII header and plane ordering.</summary>
    /// <param name="sample">The generated geometry and raw packed frame payload.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task CheckEncodedPayloadAsync(FrameSample sample, CancellationToken cancellationToken)
    {
        const int SamplingFactor = 2;
        const int LumaToChroma = SamplingFactor * SamplingFactor;
        var (size, planes) = sample;
        var width = size.Width * SamplingFactor;
        var height = size.Height * SamplingFactor;
        var chromaLength = size.Width * size.Height;
        var lumaLength = chromaLength * LumaToChroma;
        var format = new Yuv4Mpeg2Format(width, height, Yuv4Mpeg2Chroma.Yuv420Jpeg, Yuv4Mpeg2Interlace.Progressive, default, default);
        var output = new ArrayBufferWriter<byte>();
        Yuv4Mpeg2Encoder.Encode(
            format,
            new(planes.AsSpan(0, lumaLength), planes.AsSpan(lumaLength, chromaLength), planes.AsSpan(lumaLength + chromaLength)),
            output,
            cancellationToken);

        var header = string.Create(CultureInfo.InvariantCulture, $"YUV4MPEG2 W{width} H{height} F0:0 Ip A0:0 C420jpeg\nFRAME\n");
        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan[..header.Length])).IsEqualTo(header);
        await Assert.That(output.WrittenSpan[header.Length..].SequenceEqual(planes)).IsTrue();
    }

    /// <summary>The generated width and height of each chroma plane.</summary>
    /// <param name="Width">The number of samples per chroma row.</param>
    /// <param name="Height">The number of chroma rows.</param>
    private readonly record struct ChromaSize(int Width, int Height)
    {
        /// <summary>Four luma and two chroma bytes per 2×2 block.</summary>
        private const int BytesPerBlock = 6;

        /// <summary>Gets the byte length of the complete 4:2:0 frame.</summary>
        internal int Bytes => Width * Height * BytesPerBlock;
    }

    /// <summary>The generated frame geometry and binary payload bytes.</summary>
    /// <param name="Size">The width and height of each chroma plane.</param>
    /// <param name="Planes">Tightly packed Y, Cb, and Cr planes in order.</param>
    private sealed record FrameSample(ChromaSize Size, byte[] Planes);
}
