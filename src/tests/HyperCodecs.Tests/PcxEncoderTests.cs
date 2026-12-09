// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Tests;

/// <summary>Checks ZSoft PCX header fields, byte runs and decoded output.</summary>
public sealed class PcxEncoderTests
{
    /// <summary>The offset of the plane count in the fixed ZSoft header.</summary>
    private const int PlaneCountOffset = 65;

    /// <summary>The upper width of the seeded round-trip generator.</summary>
    private const int MaximumFuzzWidth = 97;

    /// <summary>The upper height of the seeded round-trip generator.</summary>
    private const int MaximumFuzzHeight = 33;

    /// <summary>The number of samples within the seeded round-trip check.</summary>
    private const int FuzzCases = 96;

    /// <summary>The reproducible CsCheck seed.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Checks literal escaping, zero padding on each plane and omitted alpha.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OddWidth_WritesVersionFiveHeaderAndPaddedPlanes(CancellationToken cancellationToken)
    {
        const int Width = 3;
        var size = new ImageSize(Width, 1);
        var writer = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> pixels = [0x11, 0x22, 0x33, 0x00, 0x11, 0x22, 0x33, 0x80, 0xC0, 0xCA, 0xFB, 0xFF];
        ReadOnlySpan<byte> prefix = [0x0A, 0x05, 0x01, 0x08, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x48, 0x00, 0x48, 0x00];
        ReadOnlySpan<byte> description = [0x03, 0x04, 0x00, 0x01, 0x00];
        byte[] payload = [0xC2, 0x11, 0xC1, 0xC0, 0x00, 0xC2, 0x22, 0xC1, 0xCA, 0x00, 0xC2, 0x33, 0xC1, 0xFB, 0x00];
        var header = new byte[PcxHeader.Length];
        prefix.CopyTo(header);
        description.CopyTo(header.AsSpan(PlaneCountOffset));

        PcxEncoder.Encode(pixels, size, writer, cancellationToken);

        await Assert.That(writer.WrittenSpan[..PcxHeader.Length].SequenceEqual(header)).IsTrue();
        await Assert.That(writer.WrittenSpan[PcxHeader.Length..].SequenceEqual(payload)).IsTrue();
    }

    /// <summary>Checks that runs can join planes but are capped and end at each row boundary.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_UniformRows_SplitsRunsAtSixtyThreeAndAtScanlineEnd(CancellationToken cancellationToken)
    {
        const int Width = 64;
        const int Height = 2;
        const byte Value = 0x6A;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(Value);
        var writer = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> expected =
        [
            0xFF, Value, 0xFF, Value, 0xFF, Value, 0xC3, Value,
            0xFF, Value, 0xFF, Value, 0xFF, Value, 0xC3, Value,
        ];

        PcxEncoder.Encode(pixels, size, writer, cancellationToken);

        await Assert.That(writer.WrittenSpan[PcxHeader.Length..].SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks channel extraction around SIMD block boundaries and verifies that padding is untouched.</summary>
    /// <param name="width">The number of visible pixels in one row.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(17)]
    public async Task PackPlanes_VectorAndScalarPaths_Agree(int width, CancellationToken cancellationToken)
    {
        const byte Padding = 0xD2;
        cancellationToken.ThrowIfCancellationRequested();
        var stride = width + (width & 1);
        var pixels = RandomData.Bytes(width, width * ImageSize.PixelBytes);
        var expected = new byte[stride * PcxHeader.RedGreenBluePlanes];
        expected.AsSpan().Fill(Padding);
        var actual = expected.AsSpan().ToArray();
        PcxEncoderPlanes.Write(pixels, expected, stride, vectorize: false);
        PcxEncoderPlanes.Write(pixels, actual, stride, Vector128.IsHardwareAccelerated);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that high-byte literals can span multiple output buffer requests within one row.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LargeLiteralRow_PreservesAllBytesAcrossChunks(CancellationToken cancellationToken)
    {
        const int Width = 9_001;
        const byte First = 0xC0;
        const byte Second = 0xFF;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = pixels.AsSpan(offset, ImageSize.PixelBytes);
            var even = ((offset / ImageSize.PixelBytes) & 1) == 0;
            pixel.Fill(even ? First : Second);
            pixel[^1] = 0;
        }

        await AssertRoundTripAsync(new(size, pixels), cancellationToken);
    }

    /// <summary>Rejects dimensions that cannot be represented by the padded stride or inclusive bottom coordinate.</summary>
    /// <param name="width">The requested width.</param>
    /// <param name="height">The requested height.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(65_535, 1)]
    [Arguments(1, 65_537)]
    public async Task Encode_HeaderFieldsOverflow_LeavesWriterEmpty(int width, int height, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => PcxEncoder.Encode(pixels, size, writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that cancellation before encoding leaves the writer unchanged.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CancelledBeforeWriting_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => PcxEncoder.Encode(new byte[ImageSize.PixelBytes], new(1, 1), writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that bounded generated images preserve RGB channels and decode as opaque.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedPixels_RoundTripsRedGreenBlue(CancellationToken cancellationToken)
    {
        var sizes = Gen.Select(Gen.Int[1, MaximumFuzzWidth], Gen.Int[1, MaximumFuzzHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);
    }

    /// <summary>Compares the managed decoder's output with the input made opaque.</summary>
    /// <param name="raster">The input pixels and dimensions.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(Raster raster, CancellationToken cancellationToken)
    {
        var (size, pixels) = raster;
        var writer = new ArrayBufferWriter<byte>();
        PcxEncoder.Encode(pixels, size, writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        var decodedSize = ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken);
        var expected = pixels.AsSpan().ToArray();
        for (var index = ImageSize.PixelBytes - 1; index < expected.Length; index += ImageSize.PixelBytes)
        {
            expected[index] = byte.MaxValue;
        }

        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>The exact packed samples and dimensions of a test image.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Pixels">The exact packed RGBA8 samples.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
