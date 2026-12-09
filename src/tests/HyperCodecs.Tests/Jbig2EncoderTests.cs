// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks T.88 file bytes, bilevel conversion, and generated round trips.</summary>
public sealed class Jbig2EncoderTests
{
    /// <summary>The largest generated width.</summary>
    private const int MaximumWidth = 79;

    /// <summary>The largest generated height.</summary>
    private const int MaximumHeight = 41;

    /// <summary>The number of generated round trips.</summary>
    private const int GeneratedCases = 96;

    /// <summary>The fixed generator seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The red contribution to integer luminance.</summary>
    private const int RedWeight = 77;

    /// <summary>The green contribution to integer luminance.</summary>
    private const int GreenWeight = 150;

    /// <summary>The blue contribution to integer luminance.</summary>
    private const int BlueWeight = 29;

    /// <summary>The normalization for the luminance weights.</summary>
    private const int WeightScale = 256;

    /// <summary>The threshold after composition onto white.</summary>
    private const int WhiteLevel = 128 * WeightScale * byte.MaxValue;

    /// <summary>Checks the stand-alone header, segment fields, and both one-pixel doubly modified read encodings.</summary>
    /// <param name="black">Whether the single pixel is black.</param>
    /// <param name="modifiedModifiedRead">The independently derived T.6 mode bits and two end-of-line codes.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false, "80080080")]
    [Arguments(true, "50010010")]
    public async Task Encode_SinglePixel_WritesExactStandaloneFile(bool black, string modifiedModifiedRead, CancellationToken cancellationToken)
    {
        // T.88 Annex D followed by page information, generic region, end-of-page, and end-of-file segments.
        var expected = "974A42320D0A1A0A0100000001"
            + "0000000030000100000013"
            + "00000001000000010000000000000000010000"
            + "0000000127000100000016"
            + "000000010000000100000000000000000001"
            + modifiedModifiedRead
            + "0000000231000100000000"
            + "0000000333000000000000";
        var shade = black ? (byte)0 : byte.MaxValue;
        var writer = new ArrayBufferWriter<byte>();
        Jbig2Encoder.Encode([shade, shade, shade, byte.MaxValue], new(1, 1), writer, cancellationToken);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(expected);
    }

    /// <summary>Checks the threshold, alpha composition, channel weights, bit order, and right-edge padding.</summary>
    /// <param name="vectorize">Whether to exercise vector conversion if supported.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Pack_ThresholdColorsAndAlpha_WritesHighBitsFirst(bool vectorize, CancellationToken cancellationToken)
    {
        const int width = 9;
        const int packedLength = 2;
        byte[] pixels =
        [
            0x7F, 0x7F, 0x7F, 0xFF, 0x80, 0x80, 0x80, 0xFF,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x7F,
            0x00, 0x00, 0x00, 0x80, 0x00, 0xFF, 0x00, 0xFF,
            0xFF, 0x00, 0x00, 0xFF, 0x00, 0x00, 0xFF, 0xFF,
            0x00, 0x00, 0x00, 0xFF,
        ];
        var packed = new byte[packedLength];
        packed.AsSpan().Fill(byte.MaxValue);
        Jbig2BilevelPacking.Pack(pixels, new(width, 1), packed, vectorize, cancellationToken);
        await Assert.That(Convert.ToHexString(packed)).IsEqualTo("8B80");
    }

    /// <summary>Checks that a cancelled call does not append any part of the page.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Encode_CancelledBeforeWriting_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jbig2Encoder.Encode([0, 0, 0, byte.MaxValue], new(1, 1), writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated colors and dimensions against the composited bilevel pixels.</summary>
    /// <param name="cancellationToken">Cancels generating, encoding, or decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task Encode_GeneratedRedGreenBlueAlpha_RoundTripsCompositedBilevelPixels(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new GeneratedBitmap(size, pixels)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);

    /// <summary>Decodes the generated file and compares its pixels with direct alpha composition.</summary>
    /// <param name="bitmap">The generated dimensions and color samples.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the check.</returns>
    private static async Task AssertRoundTripAsync(GeneratedBitmap bitmap, CancellationToken cancellationToken)
    {
        var (size, pixels) = bitmap;
        var writer = new ArrayBufferWriter<byte>();
        Jbig2Encoder.Encode(pixels, size, writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        var decodedSize = Jbig2Images.Decode(writer.WrittenSpan, 1, decoded, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(CompositeToBilevel(pixels))).IsTrue();
    }

    /// <summary>Computes the expected opaque bilevel red-green-blue-alpha bitmap.</summary>
    /// <param name="pixels">The input samples.</param>
    /// <returns>The expected samples.</returns>
    private static byte[] CompositeToBilevel(ReadOnlySpan<byte> pixels)
    {
        const int blue = sizeof(ushort);
        const int alpha = ImageSize.PixelBytes - 1;
        var expected = new byte[pixels.Length];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var luminance = (pixels[offset] * RedWeight) + (pixels[offset + 1] * GreenWeight) + (pixels[offset + blue] * BlueWeight);
            var opacity = pixels[offset + alpha];
            var composite = (luminance * opacity) + ((byte.MaxValue - opacity) * byte.MaxValue * WeightScale);
            var shade = composite < WhiteLevel ? (byte)0 : byte.MaxValue;
            expected.AsSpan(offset, alpha).Fill(shade);
            expected[offset + alpha] = byte.MaxValue;
        }

        return expected;
    }

    /// <summary>A generated shape and its straight red-green-blue-alpha samples.</summary>
    /// <param name="Size">The width and height.</param>
    /// <param name="Pixels">The top-down straight RGBA8 bitmap.</param>
    private sealed record GeneratedBitmap(ImageSize Size, byte[] Pixels);
}
