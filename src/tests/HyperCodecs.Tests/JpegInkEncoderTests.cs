// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using static HyperCodecs.Tests.JpegSamplingTests;

namespace HyperCodecs.Tests;

/// <summary>Checks standalone Adobe CMYK and YCCK framing, ink polarity and sample order.</summary>
public sealed class JpegInkEncoderTests
{
    /// <summary>The quality with a quantisation step of one for every coefficient.</summary>
    private const int ExactQuality = 100;

    /// <summary>The number of sample bytes in an input pixel.</summary>
    private const int Channels = 4;

    /// <summary>An image exercising complete blocks and partial right and bottom edges.</summary>
    private static readonly ImageSize Size = new(19, 27);

    /// <summary>Checks the APP14 framing, named CMYK components and shared quantisation pair.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    public async Task EncodeCyanMagentaYellowBlack32_WritesStandaloneAdobeCyanMagentaYellowBlack(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeCyanMagentaYellowBlack32([0, 0, 0, 0], new(1, 1), ExactQuality, output, cancellationToken);
        var encoded = output.WrittenSpan;
        var adobe = HasAdobeMarker(encoded, 0);
        var frame = GetSegment(encoded, JpegMarker.StartOfFrame0).EndsWith("\u0004C\u0011\0M\u0011\0Y\u0011\0K\u0011\0"u8);
        var tables = GetSegment(encoded, JpegMarker.DefineQuantisationTable).Length;
        var scan = GetSegment(encoded, JpegMarker.StartOfScan).SequenceEqual("\u0004C\0M\0Y\0K\0\0?\0"u8);

        await Assert.That(adobe).IsTrue();
        await Assert.That(frame).IsTrue();
        await Assert.That(tables).IsEqualTo(JpegDiscreteCosineTransformOrder.Coefficients + 1);
        await Assert.That(scan).IsTrue();
    }

    /// <summary>Checks that K and Y use the same sampling and table pair while Cb and Cr may be reduced.</summary>
    /// <param name="subsampling">The requested chroma resolution.</param>
    /// <param name="lumaGrid">The expected packed Y and K sampling factors.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    [Arguments(JpegChromaSubsampling.Yuv444, 0x11)]
    [Arguments(JpegChromaSubsampling.Yuv422, 0x21)]
    [Arguments(JpegChromaSubsampling.Yuv420, 0x22)]
    public async Task EncodeLumaChromaBlack_StoresBlackAtFullResolution(JpegChromaSubsampling subsampling, int lumaGrid, CancellationToken cancellationToken)
    {
        const byte LumaChromaBlackTransform = 2;
        var inks = BlackGrid();
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeLumaChromaBlack(inks, Size, ExactQuality, subsampling, output, cancellationToken);
        var encoded = output.WrittenSpan;
        var adobe = HasAdobeMarker(encoded, LumaChromaBlackTransform);
        ReadOnlySpan<byte> expected = [0x04, 0x01, (byte)lumaGrid, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01, 0x04, (byte)lumaGrid, 0x00];
        var frame = GetSegment(encoded, JpegMarker.StartOfFrame0).EndsWith(expected);
        var scan = GetSegment(encoded, JpegMarker.StartOfScan).SequenceEqual("\u0004\u0001\0\u0002\u0011\u0003\u0011\u0004\0\0?\0"u8);
        var decoded = new byte[inks.Length];
        var size = ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken);

        await Assert.That(adobe).IsTrue();
        await Assert.That(frame).IsTrue();
        await Assert.That(scan).IsTrue();
        await Assert.That(size).IsEqualTo(Size);
        await Assert.That(MatchesBlackGrid(inks, decoded)).IsTrue();
    }

    /// <summary>Checks independently calculated colors for constant non-neutral ink and black.</summary>
    /// <param name="transformed">Whether to encode YCCK rather than CMYK.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_InkPolarity_ProducesExpectedRedGreenBlue(bool transformed, CancellationToken cancellationToken)
    {
        ReadOnlySpan<byte> inks = [0xC4, 0x23, 0x66, 0x51];
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += Channels)
        {
            inks.CopyTo(pixels.AsSpan(offset));
        }

        var output = new ArrayBufferWriter<byte>();
        Encode(pixels, Size, ExactQuality, transformed, JpegChromaSubsampling.Yuv420, output, cancellationToken);
        var decoded = new byte[pixels.Length];
        var size = ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(Size);
        await Assert.That(MatchesUniformRedGreenBlue(decoded, pixels)).IsTrue();
    }

    /// <summary>Rejects missing input and unknown sampling before committing any markers.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    public async Task Encode_InvalidInput_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => JpegEncoder.EncodeCyanMagentaYellowBlack32([0], new(1, 1), ExactQuality, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => JpegEncoder.EncodeLumaChromaBlack([0, 0, 0, 0], new(1, 1), ExactQuality, (JpegChromaSubsampling)(-1), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        await Assert.That(() => JpegEncoder.EncodeLumaChromaBlack([0, 0, 0, 0], new(1, 1), ExactQuality, JpegChromaSubsampling.Yuv444, output, cancelled.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Exercises edge dimensions, all quality values and packed ink bytes through every profile.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    [Test]
    public void Encode_GeneratedInk_DecodesInEveryProfile(CancellationToken cancellationToken)
    {
        const int Largest = 39;
        const int Cases = 64;
        const string Seed = "0000007mYRGG";
        Gen.Select(
                Gen.Int[1, Largest],
                Gen.Int[1, Largest],
                Gen.Int[1, ExactQuality],
                Gen.Int,
                static (width, height, quality, seed) => new GeneratedInk(new(width, height), quality, seed))
            .Sample(image => RoundTrips(image, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks the first application segment, excluding JFIF, and the declared transform.</summary>
    /// <param name="encoded">The complete JPEG.</param>
    /// <param name="transform">The expected APP14 code.</param>
    /// <returns>Whether the APP14 header has the expected framing and color code.</returns>
    private static bool HasAdobeMarker(ReadOnlySpan<byte> encoded, byte transform)
    {
        ReadOnlySpan<byte> prefix = [0xFF, 0xD8, 0xFF, 0xEE, 0x00, 0x0E];
        return encoded.StartsWith(prefix) && encoded[prefix.Length..].StartsWith("Adobe\0e\0\0\0\0"u8)
            && GetSegment(encoded, JpegMarker.Application14)[^1] == transform;
    }

    /// <summary>Creates distinct black levels for the full-resolution blocks of a YCCK minimum coded unit.</summary>
    /// <returns>The four ink channels, with only K populated.</returns>
    private static byte[] BlackGrid()
    {
        const int Step = 0x20;
        const int Block = JpegDiscreteCosineTransformOrder.Side;
        var pixels = new byte[Size.RedGreenBlueAlphaByteCount];
        for (var y = 0; y < Size.Height; y++)
        {
            for (var x = 0; x < Size.Width; x++)
            {
                var offset = (((y * Size.Width) + x) * Channels) + Channels - 1;
                pixels[offset] = (byte)(((y / Block) + (x / Block)) * Step);
            }
        }

        return pixels;
    }

    /// <summary>Verifies all decoded pixels against the original black grid.</summary>
    /// <param name="inks">The source ink values.</param>
    /// <param name="decoded">The rendered RGB values.</param>
    /// <returns>Whether every full-resolution black sample is retained.</returns>
    private static bool MatchesBlackGrid(ReadOnlySpan<byte> inks, ReadOnlySpan<byte> decoded)
    {
        const int Blue = Channels - 2;
        for (var offset = 0; offset < decoded.Length; offset += Channels)
        {
            var expected = byte.MaxValue - inks[offset + Channels - 1];
            if (decoded[offset] != expected || decoded[offset + 1] != expected || decoded[offset + Blue] != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Verifies the RGB channels using the simple multiplicative CMYK model.</summary>
    /// <param name="decoded">The rendered RGBA samples.</param>
    /// <param name="source">The original packed CMYK samples.</param>
    /// <returns>Whether the RGBA samples have the expected ink polarity and color.</returns>
    private static bool MatchesUniformRedGreenBlue(ReadOnlySpan<byte> decoded, ReadOnlySpan<byte> source)
    {
        const int Tolerance = 2;
        for (var offset = 0; offset < decoded.Length; offset += Channels)
        {
            for (var channel = 0; channel < Channels - 1; channel++)
            {
                var expected = (byte.MaxValue - source[offset + channel]) * (byte.MaxValue - source[offset + Channels - 1]) / byte.MaxValue;
                if (Math.Abs(decoded[offset + channel] - expected) > Tolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks independently generated ink data in all four writer profiles.</summary>
    /// <param name="image">The generated image dimensions, quality and input seed.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the images all decode to their declared dimensions.</returns>
    private static bool RoundTrips(GeneratedInk image, CancellationToken cancellationToken)
    {
        var (size, quality, seed) = image;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(pixels);
        var output = new ArrayBufferWriter<byte>();
        var decoded = new byte[pixels.Length];
        JpegEncoder.EncodeCyanMagentaYellowBlack32(pixels, size, quality, output, cancellationToken);
        if (ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken) != size)
        {
            return false;
        }

        foreach (var sampling in Enum.GetValues<JpegChromaSubsampling>())
        {
            output.ResetWrittenCount();
            JpegEncoder.EncodeLumaChromaBlack(pixels, size, quality, sampling, output, cancellationToken);
            if (ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken) != size)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Calls the selected ink writer for a shared test.</summary>
    /// <param name="pixels">The packed ink values.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="quality">The JPEG quality.</param>
    /// <param name="transformed">Whether to transform the color channels.</param>
    /// <param name="sampling">The chroma resolution when transformed.</param>
    /// <param name="output">The encoded output writer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void Encode(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int quality,
        bool transformed,
        JpegChromaSubsampling sampling,
        IBufferWriter<byte> output,
        CancellationToken cancellationToken)
    {
        if (transformed)
        {
            JpegEncoder.EncodeLumaChromaBlack(pixels, size, quality, sampling, output, cancellationToken);
        }
        else
        {
            JpegEncoder.EncodeCyanMagentaYellowBlack32(pixels, size, quality, output, cancellationToken);
        }
    }

    /// <summary>A reproducible generated CMYK input.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Quality">The writer quality.</param>
    /// <param name="Seed">The source of packed sample values.</param>
    private readonly record struct GeneratedInk(ImageSize Size, int Quality, int Seed);
}
