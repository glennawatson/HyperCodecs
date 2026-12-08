// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks HEVC PCM framing and exact planar sample recovery.</summary>
public sealed class H265PcmEncoderTests
{
    /// <summary>The luma side of a complete PCM coding block.</summary>
    private const int BlockSide = 32;

    /// <summary>The scale from a 4:2:0 chroma axis to a luma axis.</summary>
    private const int ChromaFactor = 2;

    /// <summary>Checks the slice header, CABAC termination, plane order and emulation prevention bytes.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OneBlock_WritesAnnexBAndExactRawSamples(CancellationToken cancellationToken)
    {
        const int NetworkAbstractionLayerCount = 4;
        const int EscapedPrefixBytes = 8;
        const int RawPrefixBytes = 1 + sizeof(ushort);
        const byte MiddleChroma = 128;
        VideoFrame frame = new(BlockSide, BlockSide, 0);
        frame.U.AsSpan().Fill(MiddleChroma);
        frame.V.AsSpan().Fill(byte.MaxValue);
        var encoded = Encode(frame, cancellationToken);
        List<NalRange> units = [];
        NetworkAbstractionLayerUnits.ListByteStream(encoded.Span, units);
        await Assert.That(units.Count).IsEqualTo(NetworkAbstractionLayerCount);
        var types = units.Select(unit => H265NetworkAbstractionLayer.TypeOf(encoded.Span.Slice(unit.Offset, unit.Length))).ToArray();
        await Assert.That(types.AsSpan().SequenceEqual([H265NetworkAbstractionLayer.VideoParameterSet, H265NetworkAbstractionLayer.SequenceParameterSet,
            H265NetworkAbstractionLayer.PictureParameterSet, H265NetworkAbstractionLayer.InstantaneousDecodingRefreshNoLeadingPictures])).IsTrue();

        var slice = units[^1];
        var networkAbstractionLayer = encoded.Slice(slice.Offset, slice.Length);
        var raw = new byte[networkAbstractionLayer.Length];
        var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayer.Span, raw, H265NetworkAbstractionLayer.HeaderBytes);
        var chromaAt = RawPrefixBytes + frame.Y.Length;
        await Assert.That(Convert.ToHexString(networkAbstractionLayer.Span[..EscapedPrefixBytes])).IsEqualTo("2801AF8680000003");
        await Assert.That(length).IsEqualTo(chromaAt + frame.U.Length + frame.V.Length + sizeof(ushort));
        await Assert.That(Convert.ToHexString(raw.AsSpan(0, RawPrefixBytes))).IsEqualTo("AF8680");
        await Assert.That(raw.AsSpan(RawPrefixBytes, frame.Y.Length).SequenceEqual(frame.Y)).IsTrue();
        await Assert.That(raw.AsSpan(chromaAt, frame.U.Length).SequenceEqual(frame.U)).IsTrue();
        await Assert.That(raw.AsSpan(chromaAt + frame.U.Length, frame.V.Length).SequenceEqual(frame.V)).IsTrue();
        await Assert.That(Convert.ToHexString(raw.AsSpan(length - sizeof(ushort), sizeof(ushort)))).IsEqualTo("FE80");
    }

    /// <summary>Checks odd and empty axes are rejected before any bytes are appended.</summary>
    /// <param name="width">The source width.</param>
    /// <param name="height">The source height.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 32)]
    [Arguments(32, 0)]
    [Arguments(1, 32)]
    [Arguments(32, 31)]
    [Arguments(4098, 32)]
    [Arguments(2048, 2048)]
    public async Task Encode_InvalidGeometry_DoesNotWrite(int width, int height, CancellationToken cancellationToken)
    {
        VideoFrame frame = new(width, height, 0);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => H265PcmEncoder.Encode(frame, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks cancellation before any bytes are appended.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_Cancelled_DoesNotWrite()
    {
        VideoFrame frame = new(BlockSide, BlockSide, 0);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => H265PcmEncoder.Encode(frame, output, new(canceled: true))).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that zero-heavy PCM survives many contexts, including the final saturated probability state.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ManyZeroBlocks_RoundTripsExactly(CancellationToken cancellationToken)
    {
        const int Width = 286;
        const int Height = 258;
        SourceSize size = new(Width, Height);
        await CheckRoundTripAsync(new(size, new byte[size.Samples]), cancellationToken);
    }

    /// <summary>Checks adapting CABAC contexts, chroma order, and right and bottom conformance windows.</summary>
    /// <param name="cancellationToken">Cancels generation or encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedPictures_RoundTripsExactly(CancellationToken cancellationToken)
    {
        const int MaximumHalfWidth = 70;
        const int MaximumHalfHeight = 53;
        const int Samples = 96;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(
            Gen.Int[1, MaximumHalfWidth],
            Gen.Int[1, MaximumHalfHeight],
            static (width, height) => new SourceSize(width * ChromaFactor, height * ChromaFactor));
        var pictures = sizes.SelectMany(static size => Gen.Byte.Array[size.Samples].Select(bytes => new SourcePicture(size, bytes)));
        await pictures.SampleAsync(picture => CheckRoundTripAsync(picture, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Encodes and checks every visible sample in the three planes.</summary>
    /// <param name="source">The generated source picture.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task CheckRoundTripAsync(SourcePicture source, CancellationToken cancellationToken)
    {
        var (size, bytes) = source;
        VideoFrame frame = new(size.Width, size.Height, 0);
        bytes.AsSpan(0, frame.Y.Length).CopyTo(frame.Y);
        bytes.AsSpan(frame.Y.Length, frame.U.Length).CopyTo(frame.U);
        bytes.AsSpan(frame.Y.Length + frame.U.Length).CopyTo(frame.V);
        var decoded = H265PcmTestDecoder.Decode(Encode(frame, cancellationToken).Span, cancellationToken);
        await Assert.That(decoded.Width).IsEqualTo(frame.Width);
        await Assert.That(decoded.Height).IsEqualTo(frame.Height);
        await Assert.That(decoded.Y.AsSpan().SequenceEqual(frame.Y)).IsTrue();
        await Assert.That(decoded.U.AsSpan().SequenceEqual(frame.U)).IsTrue();
        await Assert.That(decoded.V.AsSpan().SequenceEqual(frame.V)).IsTrue();
    }

    /// <summary>Encodes one frame into an in-memory byte stream.</summary>
    /// <param name="frame">The source picture.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The encoded picture and parameter sets.</returns>
    private static ReadOnlyMemory<byte> Encode(VideoFrame frame, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        H265PcmEncoder.Encode(frame, output, cancellationToken);
        return output.WrittenMemory;
    }

    /// <summary>Represents even picture axes with 4:2:0 chroma.</summary>
    /// <param name="Width">The luma width.</param>
    /// <param name="Height">The luma height.</param>
    private readonly record struct SourceSize(int Width, int Height)
    {
        /// <summary>Gets the sample count of the three planes.</summary>
        internal int Samples => (Width * Height) + ((Width * Height) / ChromaFactor);
    }

    /// <summary>Represents generated planar YUV420 samples.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Bytes">The Y, Cb and Cr sample data.</param>
    private sealed record SourcePicture(SourceSize Size, byte[] Bytes);
}
