// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks baseline JPEG framing, independent colour values and generated raster inputs.</summary>
public sealed class JpegEncoderTests
{
    /// <summary>The APP0 marker value.</summary>
    private const byte Application0 = 0xE0;

    /// <summary>The SOI marker word.</summary>
    private const ushort StartOfImage = 0xFFD8;

    /// <summary>The EOI marker word.</summary>
    private const ushort EndOfImage = 0xFFD9;

    /// <summary>The expected 4:4:4 sampling code for every component.</summary>
    private const byte FullSampling = 0x11;

    /// <summary>The baseline sample precision.</summary>
    private const int BytePrecision = 8;

    /// <summary>The maximum expected rounding difference from the independent reference colours.</summary>
    private const int ReferenceTolerance = 2;

    /// <summary>The largest average absolute RGB error tolerated on noisy input at quality 90.</summary>
    private const int MeanErrorLimit = 32;

    /// <summary>The number of generated rasters per property check.</summary>
    private const int GeneratedCases = 48;

    /// <summary>The maximum dimension for a generated raster.</summary>
    private const int MaximumEdge = 35;

    /// <summary>The deterministic CsCheck seed for dimensions and pixel data.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The odd-sized reference raster exercises both full and partial blocks.</summary>
    private static readonly ImageSize ReferenceSize = new(9, 5);

    /// <summary>Checks the JFIF signature, fixed quantisation, frame process and sampling factors.</summary>
    /// <param name="cancellationToken">Cancels encoding and header parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Encode_WritesBaselineJfifWithFullSampling(CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(new byte[ReferenceSize.RedGreenBlueAlphaByteCount], ReferenceSize, destination, cancellationToken);
        var header = JpegHeader.Read(destination.WrittenSpan, sizeOnly: false, cancellationToken);
        await Assert.That(header.Size).IsEqualTo(ReferenceSize);
        await Assert.That(header.Process).IsEqualTo(JpegMarker.StartOfFrame0);
        await Assert.That(header.Precision).IsEqualTo(BytePrecision);
        await Assert.That(HasExpectedMarkers(destination.WrittenSpan)).IsTrue();
        await Assert.That(HasFullSampling(destination.WrittenSpan, header)).IsTrue();
    }

    /// <summary>Checks edge padding and decoded primary colours against the T.871 §7 equations.</summary>
    /// <param name="input">The packed RGB reference colour.</param>
    /// <param name="reference">The T.871 reconstructed colour after the fixed JPEG quantisation.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0x000000U, 0x000000U)]
    [Arguments(0xFFFFFFU, 0xFFFFFFU)]
    [Arguments(0xFF0000U, 0xFE0000U)]
    [Arguments(0x00FF00U, 0x00FF01U)]
    [Arguments(0x0000FFU, 0x0000FEU)]
    public async Task Encode_SolidRedGreenBlue_AgreesWithIndependentColourValues(uint input, uint reference, CancellationToken cancellationToken)
    {
        var redGreenBlueAlpha = MakeSolid(input);
        var encoded = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(redGreenBlueAlpha, ReferenceSize, encoded, cancellationToken);
        var decoded = new byte[ReferenceSize.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(encoded.WrittenMemory, decoded, cancellationToken)).IsEqualTo(ReferenceSize);
        await Assert.That(MaximumColourError(decoded, reference)).IsLessThanOrEqualTo(ReferenceTolerance);
        await Assert.That(IsOpaque(decoded)).IsTrue();
    }

    /// <summary>Checks that a pre-cancelled operation does not write even a file signature.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Encode_PreCancelled_WritesNothing()
    {
        var destination = new ArrayBufferWriter<byte>();
        var pixels = new byte[ReferenceSize.RedGreenBlueAlphaByteCount];
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => JpegEncoder.Encode(pixels, ReferenceSize, destination, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks odd dimensions, noisy colours and unchanged output when only alpha varies.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    [Test]
    public void Encode_GeneratedRedGreenBlueAlpha_RoundTripsWithOpaqueAlpha(CancellationToken cancellationToken)
    {
        var generated = Gen.Select(
            Gen.Int[1, MaximumEdge],
            Gen.Int[1, MaximumEdge],
            Gen.Int,
            static (width, height, seed) => new GeneratedRaster(new(width, height), seed));
        generated.Sample(input => CheckGenerated(input, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);
    }

    /// <summary>Checks marker order and the first luminance step of the fixed 90-quality profile.</summary>
    /// <param name="source">An encoded JPEG.</param>
    /// <returns>Whether the expected markers and payloads are present.</returns>
    private static bool HasExpectedMarkers(ReadOnlySpan<byte> source)
    {
        if (BinaryPrimitives.ReadUInt16BigEndian(source) != StartOfImage || BinaryPrimitives.ReadUInt16BigEndian(source[^sizeof(ushort)..]) != EndOfImage)
        {
            return false;
        }

        var remaining = source[sizeof(ushort)..];
        var application = JpegHeader.ReadMarker(ref remaining);
        var jfif = JpegHeader.ReadSegment(ref remaining);
        var table = JpegHeader.ReadMarker(ref remaining);
        var quantisation = JpegHeader.ReadSegment(ref remaining);
        return (byte)application == Application0 && jfif.StartsWith("JFIF\0"u8) && table == JpegMarker.DefineQuantisationTable
            && quantisation.StartsWith("\0\u0003\u0002\u0002"u8);
    }

    /// <summary>Checks all three frame descriptors for 1:1 horizontal and vertical sampling.</summary>
    /// <param name="source">The encoded JPEG.</param>
    /// <param name="header">The parsed frame header.</param>
    /// <returns>Whether all three components use full sampling.</returns>
    private static bool HasFullSampling(ReadOnlySpan<byte> source, in JpegHeader header)
    {
        const int Components = 3;
        if (header.Components != Components)
        {
            return false;
        }

        var offset = header.ComponentsOffset + 1;
        for (var index = 0; index < header.Components; index++)
        {
            if (source[offset] != FullSampling)
            {
                return false;
            }

            offset += JpegHeader.ComponentBytes;
        }

        return true;
    }

    /// <summary>Fills a reference image with one packed RGB colour and transparent alpha.</summary>
    /// <param name="redGreenBlue">The packed RGB channels in display order.</param>
    /// <returns>The reference pixels in RGBA order.</returns>
    private static byte[] MakeSolid(uint redGreenBlue)
    {
        var redGreenBlueAlpha = new byte[ReferenceSize.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < redGreenBlueAlpha.Length; offset += ImageSize.PixelBytes)
        {
            BinaryPrimitives.WriteUInt32BigEndian(redGreenBlueAlpha.AsSpan(offset), redGreenBlue << BytePrecision);
        }

        return redGreenBlueAlpha;
    }

    /// <summary>Measures the largest absolute RGB channel difference against a solid reference.</summary>
    /// <param name="pixels">The decoded RGBA values.</param>
    /// <param name="reference">The expected RGB colour.</param>
    /// <returns>The largest absolute channel difference, excluding alpha.</returns>
    private static int MaximumColourError(ReadOnlySpan<byte> pixels, uint reference)
    {
        Span<byte> redGreenBlueAlpha = stackalloc byte[ImageSize.PixelBytes];
        BinaryPrimitives.WriteUInt32BigEndian(redGreenBlueAlpha, reference << BytePrecision);
        var maximum = 0;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            for (var channel = 0; channel < ImageSize.PixelBytes - 1; channel++)
            {
                maximum = Math.Max(maximum, Math.Abs(pixels[offset + channel] - redGreenBlueAlpha[channel]));
            }
        }

        return maximum;
    }

    /// <summary>Checks every alpha channel for opacity.</summary>
    /// <param name="pixels">The decoded straight RGBA pixels.</param>
    /// <returns>Whether every pixel is opaque.</returns>
    private static bool IsOpaque(ReadOnlySpan<byte> pixels)
    {
        for (var offset = ImageSize.PixelBytes - 1; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (pixels[offset] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks for identical encoding after changing only alpha, then checks decoded dimensions and colour error.</summary>
    /// <param name="input">The generated geometry and random seed.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the generated input satisfies the baseline roundtrip properties.</returns>
    private static bool CheckGenerated(GeneratedRaster input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (size, seed) = input;
        var source = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(source);
        var encoded = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(source, size, encoded, cancellationToken);
        for (var offset = ImageSize.PixelBytes - 1; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            source[offset] ^= byte.MaxValue;
        }

        var second = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(source, size, second, cancellationToken);
        var decoded = new byte[source.Length];
        return encoded.WrittenSpan.SequenceEqual(second.WrittenSpan)
            && ImageDecoders.Decode(encoded.WrittenMemory, decoded, cancellationToken) == size
            && IsOpaque(decoded) && ColourErrorWithinLimit(source, decoded);
    }

    /// <summary>Checks the average colour error without letting the ignored input alpha affect the result.</summary>
    /// <param name="source">The input pixels.</param>
    /// <param name="decoded">The decoded pixels.</param>
    /// <returns>Whether the mean absolute RGB error is within the test bound.</returns>
    private static bool ColourErrorWithinLimit(ReadOnlySpan<byte> source, ReadOnlySpan<byte> decoded)
    {
        const int ColourChannels = ImageSize.PixelBytes - 1;
        var error = 0;
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            for (var channel = 0; channel < ColourChannels; channel++)
            {
                error += Math.Abs(source[offset + channel] - decoded[offset + channel]);
            }
        }

        return error <= (source.Length / ImageSize.PixelBytes) * ColourChannels * MeanErrorLimit;
    }

    /// <summary>The dimensions and seed of one generated raster.</summary>
    /// <param name="Size">The generated width and height.</param>
    /// <param name="Seed">The seed that determines the RGBA bytes.</param>
    private readonly record struct GeneratedRaster(ImageSize Size, int Seed);
}
