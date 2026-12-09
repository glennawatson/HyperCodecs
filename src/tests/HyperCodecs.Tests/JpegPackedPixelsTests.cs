// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks that the JPEG writer reads packed colour pixels without changing the coding profile.</summary>
public sealed class JpegPackedPixelsTests
{
    /// <summary>The number of bytes in a packed RGB pixel.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The quality used for comparison of encoded bytes.</summary>
    private const int Quality = 93;

    /// <summary>The largest dimension in the generated images.</summary>
    private const int MaximumSide = 41;

    /// <summary>The number of generated pictures tested with each sampling profile.</summary>
    private const int Cases = 80;

    /// <summary>The deterministic seed for the image shapes and contents.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Checks exact output at block and short-row boundaries, with and without alpha blending.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="opaque">Whether every BGRA pixel has full opacity.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1, 1, false)]
    [Arguments(7, 9, false)]
    [Arguments(8, 1, true)]
    [Arguments(8, 8, false)]
    [Arguments(19, 27, false)]
    [Arguments(19, 27, true)]
    public async Task Encode_BlockBoundaries_MatchesReferenceRaster(int width, int height, bool opaque, CancellationToken cancellationToken) =>
        await Assert.That(MatchesReference(new(new(width, height), width, opaque), cancellationToken)).IsTrue();

    /// <summary>Checks generated input with each sampling profile and both colour encoders.</summary>
    /// <param name="cancellationToken">Cancels processing between generated images.</param>
    [Test]
    public void Encode_GeneratedPackedPixels_MatchesReferenceRaster(CancellationToken cancellationToken)
    {
        var rasters = Gen.Select(
            Gen.Int[1, MaximumSide],
            Gen.Int[1, MaximumSide],
            Gen.Int,
            Gen.Bool,
            static (width, height, seed, opaque) => new Raster(new(width, height), seed, opaque));
        rasters.Sample(raster => MatchesReference(raster, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that an invalid packed length fails before writing the JFIF header.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Encode_InvalidPackedLengths_DoNotWrite(CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        var size = new ImageSize(1, 1);
        const JpegChromaSubsampling Sampling = JpegChromaSubsampling.Yuv420;
        await Assert.That(() => JpegEncoder.EncodeRedGreenBlue24([1, 0], size, Quality, Sampling, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => JpegEncoder.EncodeBlueGreenRedAlpha32([1, 0, 1], size, Quality, Sampling, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares fresh packed encoding with the established four-byte RGB entry point.</summary>
    /// <param name="raster">The generated input dimensions and contents.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>Whether all sampling profiles emit the same JPEG bytes as the reference path.</returns>
    private static bool MatchesReference(Raster raster, CancellationToken cancellationToken)
    {
        var pixels = new byte[raster.Size.RedGreenBlueAlphaByteCount];
        var redGreenBlue24 = new byte[raster.Size.Width * raster.Size.Height * RedGreenBlueBytes];
        var flattened = new byte[pixels.Length];
        new SeededRandom(raster.Seed).NextBytes(pixels);
        MakeReference(pixels, redGreenBlue24, flattened, raster.Opaque);
        var expected = new ArrayBufferWriter<byte>();
        var actual = new ArrayBufferWriter<byte>();
        foreach (var sampling in Enum.GetValues<JpegChromaSubsampling>())
        {
            if (!MatchesRedGreenBlue24(raster.Size, redGreenBlue24, expected, actual, sampling, cancellationToken))
            {
                return false;
            }

            expected.ResetWrittenCount();
            actual.ResetWrittenCount();
            JpegEncoder.Encode(flattened, raster.Size, Quality, sampling, expected, cancellationToken);
            JpegEncoder.EncodeBlueGreenRedAlpha32(pixels, raster.Size, Quality, sampling, actual, cancellationToken);
            if (!actual.WrittenSpan.SequenceEqual(expected.WrittenSpan))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares RGB24 with the same RGB samples expanded to four bytes per pixel.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="redGreenBlue24">The packed RGB samples.</param>
    /// <param name="expected">Reusable writer for the expanded image.</param>
    /// <param name="actual">Reusable writer for the packed image.</param>
    /// <param name="sampling">The requested chroma resolution.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>Whether the encoded bytes match.</returns>
    private static bool MatchesRedGreenBlue24(
        ImageSize size,
        ReadOnlySpan<byte> redGreenBlue24,
        ArrayBufferWriter<byte> expected,
        ArrayBufferWriter<byte> actual,
        JpegChromaSubsampling sampling,
        CancellationToken cancellationToken)
    {
        var expanded = new byte[size.RedGreenBlueAlphaByteCount];
        for (var source = 0; source < redGreenBlue24.Length; source += RedGreenBlueBytes)
        {
            redGreenBlue24.Slice(source, RedGreenBlueBytes).CopyTo(expanded.AsSpan(source / RedGreenBlueBytes * ImageSize.PixelBytes));
        }

        expected.ResetWrittenCount();
        actual.ResetWrittenCount();
        JpegEncoder.Encode(expanded, size, Quality, sampling, expected, cancellationToken);
        JpegEncoder.EncodeRedGreenBlue24(redGreenBlue24, size, Quality, sampling, actual, cancellationToken);
        return actual.WrittenSpan.SequenceEqual(expected.WrittenSpan);
    }

    /// <summary>Creates independent opaque RGB and white-matted RGB views of a BGRA input.</summary>
    /// <param name="blueGreenRedAlpha">The straight, blue-first source pixels.</param>
    /// <param name="redGreenBlue24">The three-byte reference pixels.</param>
    /// <param name="flattened">The four-byte reference pixels after compositing.</param>
    /// <param name="opaque">Whether to force full opacity on the source pixels.</param>
    private static void MakeReference(Span<byte> blueGreenRedAlpha, Span<byte> redGreenBlue24, Span<byte> flattened, bool opaque)
    {
        const int RedIndex = RedGreenBlueBytes - 1;
        for (var index = 0; index < blueGreenRedAlpha.Length; index += ImageSize.PixelBytes)
        {
            if (opaque)
            {
                blueGreenRedAlpha[index + RedGreenBlueBytes] = byte.MaxValue;
            }

            var alpha = blueGreenRedAlpha[index + RedGreenBlueBytes];
            var offset = index / ImageSize.PixelBytes * RedGreenBlueBytes;
            for (var channel = 0; channel < RedGreenBlueBytes; channel++)
            {
                var sample = blueGreenRedAlpha[index + RedIndex - channel];
                redGreenBlue24[offset + channel] = sample;
                flattened[index + channel] = JpegBlueGreenRedAlphaMatteTests.Reference(sample, alpha);
            }
        }
    }

    /// <summary>Describes one generated packed image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Seed">The seed for the source pixels.</param>
    /// <param name="Opaque">Whether all pixels have full opacity.</param>
    private readonly record struct Raster(ImageSize Size, int Seed, bool Opaque);
}
