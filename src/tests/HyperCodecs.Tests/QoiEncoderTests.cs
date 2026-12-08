// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Qoi;

namespace HyperCodecs.Tests;

/// <summary>Checks exact QOI chunk bytes and lossless round trips from generated RGBA rasters.</summary>
public sealed class QoiEncoderTests
{
    /// <summary>The upper bound on either edge of a generated raster.</summary>
    private const int MaximumEdge = 47;

    /// <summary>The largest generated repeat group, which exceeds the legal limit per QOI run.</summary>
    private const int MaximumRepeat = 97;

    /// <summary>The number of generated rasters per property.</summary>
    private const int FuzzCases = 96;

    /// <summary>The fixed CsCheck seed for repeatable failures.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Verifies exact QOI bytes when appending to a writer from unaligned input.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_AllChunkTypes_WritesExactBytes(CancellationToken cancellationToken)
    {
        const int Width = 4;
        const int Height = 2;
        byte[] pixels =
        [
            0xA5,
            0x00, 0x00, 0x00, 0xFF,
            0x00, 0x00, 0x00, 0xFF,
            0xFE, 0x00, 0x01, 0xFF,
            0x02, 0xFD, 0xF6, 0xFF,
            0x11, 0x22, 0x33, 0x44,
            0x91, 0xA2, 0xB4, 0x44,
            0x11, 0x22, 0x33, 0x44,
            0x57, 0x82, 0xB8, 0x00,
        ];
        byte[] expected =
        [
            .."prefix"u8,
            .."qoif"u8, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x02, 0x04, 0x00,
            0xC1, 0x4B, 0x9D, 0xF0, 0xFF, 0x11, 0x22, 0x33, 0x44, 0xFE, 0x91, 0xA2, 0xB4,
            0x2E, 0xFF, 0x57, 0x82, 0xB8, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
        ];
        var writer = new ArrayBufferWriter<byte>();
        writer.Write("prefix"u8);
        QoiEncoder.Encode(pixels.AsSpan(1), new(Width, Height), writer, cancellationToken);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Convert.ToHexString(expected));
    }

    /// <summary>Checks that a 129-pixel run crosses rows and splits into 62, 62 and 5 pixels.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LongRun_SplitsAtTheFormatLimit(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 43;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var alpha = ImageSize.PixelBytes - 1; alpha < pixels.Length; alpha += ImageSize.PixelBytes)
        {
            pixels[alpha] = byte.MaxValue;
        }

        byte[] expected =
        [
            .."qoif"u8, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x2B, 0x04, 0x00,
            0xFD, 0xFD, 0xC4,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
        ];
        var writer = new ArrayBufferWriter<byte>();
        QoiEncoder.Encode(pixels, size, writer, cancellationToken);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Convert.ToHexString(expected));
    }

    /// <summary>Verifies cancellation before any bytes reach the writer.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CanceledBeforeWriting_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await canceled.CancelAsync();
        var writer = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => QoiEncoder.Encode(pixels, new(1, 1), writer, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies the encoder does not partially write a raster with the wrong byte count.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WrongPixelLength_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => QoiEncoder.Encode([], new(1, 1), writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated images with changing alpha and optional long runs through the public decoder.</summary>
    /// <param name="withRuns">Whether to repeat pixels in groups across row boundaries.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Encode_GeneratedRedGreenBlueAlphaImages_RoundTripsEveryByte(bool withRuns, CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumEdge], Gen.Int[1, MaximumEdge], static (width, height) => new ImageSize(width, height))
            .SelectMany(size => Gen.Select(Gen.Byte.Array[size.RedGreenBlueAlphaByteCount], Gen.Int[1, MaximumRepeat], (pixels, repeat) => new Sample(size, pixels, repeat)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, withRuns, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks dimensions and exact RGBA bytes for a generated sample.</summary>
    /// <param name="sample">The generated image and repeat length.</param>
    /// <param name="withRuns">Whether to repeat pixels.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(Sample sample, bool withRuns, CancellationToken cancellationToken)
    {
        var (size, pixels, repeat) = sample;
        if (withRuns)
        {
            pixels = [.. pixels];
            RepeatPixels(pixels, repeat, cancellationToken);
        }

        var writer = new ArrayBufferWriter<byte>();
        QoiEncoder.Encode(pixels, size, writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        var decodedSize = ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Copies the first pixel in every group over the rest of its group.</summary>
    /// <param name="pixels">The input raster.</param>
    /// <param name="repeat">The maximum number of pixels in each group.</param>
    /// <param name="cancellationToken">Cancels sample generation.</param>
    private static void RepeatPixels(Span<byte> pixels, int repeat, CancellationToken cancellationToken)
    {
        var groupLength = repeat * ImageSize.PixelBytes;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(pixels.Length, groupLength);
            var pixel = pixels[..ImageSize.PixelBytes];
            for (var offset = ImageSize.PixelBytes; offset < length; offset += ImageSize.PixelBytes)
            {
                pixel.CopyTo(pixels[offset..]);
            }

            pixels = pixels[length..];
        }
    }

    /// <summary>A generated image and its candidate run length.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The generated straight RGBA8 bytes.</param>
    /// <param name="Repeat">The number of pixels in a repeat group.</param>
    private sealed record Sample(ImageSize Size, byte[] Pixels, int Repeat);
}
