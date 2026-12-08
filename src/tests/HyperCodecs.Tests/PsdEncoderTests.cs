// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>Checks the PSD and PSB raw composite writer against exact bytes and round trips.</summary>
public sealed class PsdEncoderTests
{
    /// <summary>The width of the two-pixel examples.</summary>
    private const int ExampleWidth = 2;

    /// <summary>The maximum generated width, allowing a vector tail and a chunk boundary.</summary>
    private const int MaximumWidth = 137;

    /// <summary>The maximum generated height.</summary>
    private const int MaximumHeight = 71;

    /// <summary>The number of generated cases per format.</summary>
    private const int FuzzCases = 96;

    /// <summary>A fixed CsCheck seed for reproducing generated pixels.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>The offset of the low byte of the file format version.</summary>
    private const int VersionOffset = 5;

    /// <summary>The PSB version byte.</summary>
    private const byte LargeVersion = 2;

    /// <summary>Gets the two opaque source pixels.</summary>
    private static ReadOnlySpan<byte> OpaquePixels => [0x11, 0x22, 0x33, 0xFF, 0x44, 0x55, 0x66, 0xFF];

    /// <summary>Gets the two transparent source pixels, including hidden red-green-blue.</summary>
    private static ReadOnlySpan<byte> TransparentPixels => [0x11, 0x22, 0x33, 0, 0, 0x80, 0xFF, 0x80];

    /// <summary>Gets the standard red-green-blue header and the empty colour and resource section lengths.</summary>
    private static ReadOnlySpan<byte> OpaquePrefix =>
    [
        0x38, 0x42, 0x50, 0x53, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0x03, 0, 0, 0, 1, 0, 0, 0, 0x02, 0, 0x08, 0, 0x03,
        0, 0, 0, 0, 0, 0, 0, 0,
    ];

    /// <summary>Gets the standard 16-bit red-green-blue-plus-alpha header with empty colour and resource sections.</summary>
    private static ReadOnlySpan<byte> TransparentPrefix =>
    [
        0x38, 0x42, 0x50, 0x53, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0x04, 0, 0, 0, 1, 0, 0, 0, 0x02, 0, 0x10, 0, 0x03,
        0, 0, 0, 0, 0, 0, 0, 0,
    ];

    /// <summary>Gets the PSD layer and mask block, empty Mt16 data, and uncompressed marker.</summary>
    private static ReadOnlySpan<byte> PsdTransparentSuffix =>
    [
        0, 0, 0, 0x14, 0, 0, 0, 0, 0, 0, 0, 0, 0x38, 0x42, 0x49, 0x4D, 0x4D, 0x74, 0x31, 0x36, 0, 0, 0, 0, 0, 0,
    ];

    /// <summary>Gets the PSB layer and mask block with its eight-byte length fields.</summary>
    private static ReadOnlySpan<byte> PsbTransparentSuffix =>
    [
        0, 0, 0, 0, 0, 0, 0, 0x1C, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0x38, 0x42, 0x49, 0x4D, 0x4D, 0x74, 0x31, 0x36, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    ];

    /// <summary>Verifies that opaque input uses RGB8 without a transparency channel or tag.</summary>
    /// <param name="large">Whether to use PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_OpaquePixels_WritesExactRawRedGreenBluePlanes(bool large, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        Encode(OpaquePixels, new(ExampleWidth, 1), writer, large, cancellationToken);
        ReadOnlySpan<byte> emptySections = large ? [0, 0, 0, 0, 0, 0, 0, 0, 0, 0] : [0, 0, 0, 0, 0, 0];
        byte[] expected = [..OpaquePrefix, ..emptySections, 0x11, 0x44, 0x22, 0x55, 0x33, 0x66];
        expected[VersionOffset] = large ? LargeVersion : (byte)1;
        await Assert.That(writer.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies the standard merged-transparency tag and big-endian sample planes.</summary>
    /// <param name="large">Whether to use PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_TransparentPixels_WritesMergedAlphaAndMatte(bool large, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        Encode(TransparentPixels, new(ExampleWidth, 1), writer, large, cancellationToken);
        var sections = large ? PsbTransparentSuffix : PsdTransparentSuffix;
        byte[] expected =
        [
            ..TransparentPrefix, ..sections,
            0x11, 0x11, 0x7F, 0x7F, 0x22, 0x22, 0xC0, 0, 0x33, 0x33, 0xFF, 0xFF, 0, 0, 0x80, 0x80,
        ];
        expected[VersionOffset] = large ? LargeVersion : (byte)1;
        await Assert.That(writer.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that cancellation before encoding leaves the destination untouched.</summary>
    /// <param name="large">Whether to use PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_AlreadyCancelled_LeavesWriterEmpty(bool large, CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        var size = new ImageSize(ExampleWidth, 1);
        await Assert.That(() => Encode(TransparentPixels, size, writer, large, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated opaque and nonopaque RGBA8 images against the composite decoder.</summary>
    /// <param name="large">Whether to use PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Encode_GeneratedRedGreenBlueAlpha8_RoundTripsEverySample(bool large, CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Select(
                Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
                Gen.Bool,
                (pixels, opaque) => new SampleImage(size, pixels, opaque)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, large, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks that a 16-bit white matte retains all byte values even at opacity one.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MinimumNonzeroOpacity_PreservesAllByteValues(CancellationToken cancellationToken)
    {
        const int Width = byte.MaxValue + 1;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < Width; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            pixels[offset] = (byte)index;
            pixels[offset + 1] = (byte)(byte.MaxValue - index);
            pixels[offset + ImageSize.PixelBytes - 1] = 1;
        }

        await AssertRoundTripAsync(new(size, pixels, false), large: false, cancellationToken);
    }

    /// <summary>Encodes and decodes a single bounded reference image.</summary>
    /// <param name="sample">The generated size, pixels, and opacity option.</param>
    /// <param name="large">Whether to use PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(SampleImage sample, bool large, CancellationToken cancellationToken)
    {
        var (size, pixels, opaque) = sample;
        if (opaque)
        {
            for (var offset = ImageSize.PixelBytes - 1; offset < pixels.Length; offset += ImageSize.PixelBytes)
            {
                pixels[offset] = byte.MaxValue;
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        Encode(pixels, size, writer, large, cancellationToken);
        var decoded = new byte[pixels.Length];
        var decodedSize = ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Writes the selected Photoshop format without passing a span through a delegate.</summary>
    /// <param name="pixels">The packed source samples.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="writer">The test output buffer.</param>
    /// <param name="large">Whether to use PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, ArrayBufferWriter<byte> writer, bool large, CancellationToken cancellationToken)
    {
        if (large)
        {
            PsdEncoder.EncodePsb(pixels, size, writer, cancellationToken);
        }
        else
        {
            PsdEncoder.EncodePsd(pixels, size, writer, cancellationToken);
        }
    }

    /// <summary>A generated test raster and opacity override.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The packed source samples.</param>
    /// <param name="Opaque">Whether to replace every opacity byte with 255.</param>
    private sealed record SampleImage(ImageSize Size, byte[] Pixels, bool Opaque);
}
