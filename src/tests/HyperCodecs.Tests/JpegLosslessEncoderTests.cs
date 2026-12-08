// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks the predictive lossless JPEG profile against exact sample values and generated layouts.</summary>
public sealed class JpegLosslessEncoderTests
{
    /// <summary>The maximum generated width or height.</summary>
    private const int MaximumEdge = 21;

    /// <summary>The number of generated dimensions, sample depths and component layouts.</summary>
    private const int SampleCount = 96;

    /// <summary>The reproducible seed for the raw input generator.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The byte step of the RGB test pattern.</summary>
    private const int PatternStep = 73;

    /// <summary>A raster covering the SIMD rows, odd tails and the row-boundary predictor.</summary>
    private static readonly ImageSize OddRedGreenBlue = new(15, 3);

    /// <summary>Checks that a packed RGBA input roundtrips without changing its three colour channels.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the comparison.</returns>
    [Test]
    public async Task Encode_RedGreenBlueOddRows_PreservesEveryColourChannel(CancellationToken cancellationToken)
    {
        var pixels = new byte[OddRedGreenBlue.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = unchecked((byte)(index * PatternStep));
        }

        var destination = new ArrayBufferWriter<byte>();
        JpegLosslessEncoder.Encode(pixels, OddRedGreenBlue, destination, cancellationToken);
        var header = JpegHeader.Read(destination.WrittenSpan, sizeOnly: false, cancellationToken);
        var output = new byte[pixels.Length];
        await Assert.That(header.Process).IsEqualTo(JpegMarker.StartOfFrame3);
        await Assert.That(header.Color).IsEqualTo(JpegColor.RedGreenBlue);
        await Assert.That(ImageDecoders.Decode(destination.WrittenMemory, output, cancellationToken)).IsEqualTo(OddRedGreenBlue);
        for (var index = ImageSize.PixelBytes - 1; index < pixels.Length; index += ImageSize.PixelBytes)
        {
            pixels[index] = byte.MaxValue;
        }

        await Assert.That(output.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks the special category-16 code, signed modulo prediction, and stuffed entropy bytes.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the golden-byte comparison.</returns>
    [Test]
    public async Task EncodeRaw_HalfRangeDifferences_UsesCategorySixteenWithoutExtraBits(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const ushort Midpoint = 1 << (JpegLosslessEncoding.MaximumPrecision - 1);
        var size = new ImageSize(Width, 1);
        ushort[] samples = [0, Midpoint, ushort.MaxValue];
        var destination = new ArrayBufferWriter<byte>();
        JpegLosslessEncoder.EncodeRaw(samples, new(size, JpegLosslessEncoding.MaximumPrecision, 1), destination, cancellationToken);

        // The differences are +32768, +32768 and +32767 modulo 65536: codes 1111001, 1111001,
        // then 1111000 followed by fifteen ones. The last two FF bytes each require stuffing.
        await Assert.That(HasEntropy(destination.WrittenSpan, [0xF3, 0xE7, 0xC7, 0xFF, 0x00, 0xFF, 0x00])).IsTrue();
        var output = new ushort[Width];
        await Assert.That(JpegLossless.DecodeRaw(destination.WrittenSpan, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(samples)).IsTrue();
    }

    /// <summary>Checks that a raw sample outside the declared precision cannot partially write a header.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the validation check.</returns>
    [Test]
    public async Task EncodeRaw_SampleAboveDeclaredRange_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        var encoding = new JpegLosslessEncoding(new(1, 1), JpegLosslessEncoding.MinimumPrecision, 1);
        await Assert.That(() => JpegLosslessEncoder.EncodeRaw([ushort.MaxValue], encoding, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes generated interleaved sample rasters and checks that no sample changes on roundtrip.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void EncodeRaw_ArbitraryLayoutAndSamples_RoundtripsExactly(CancellationToken cancellationToken)
    {
        var layout = Gen.Select(
            Gen.Int[1, MaximumEdge],
            Gen.Int[1, MaximumEdge],
            Gen.Int[JpegLosslessEncoding.MinimumPrecision, JpegLosslessEncoding.MaximumPrecision],
            Gen.Int[1, JpegLosslessEncoding.MaximumComponents],
            static (width, height, precision, components) => new JpegLosslessEncoding(new(width, height), precision, components));
        Gen.Select(layout, Gen.Int, static (encoding, seed) => new GeneratedSamples(encoding, seed)).Sample(
            input => Roundtrips(input.Encoding, input.Seed, cancellationToken),
            seed: Seed,
            iter: SampleCount,
            threads: 1);
    }

    /// <summary>Checks the original entropy bytes, including stuffing, and the following end marker.</summary>
    /// <param name="source">The image written by the encoder.</param>
    /// <param name="expected">The predicted compressed bytes.</param>
    /// <returns>Whether the entropy segment has the expected byte sequence.</returns>
    private static bool HasEntropy(ReadOnlySpan<byte> source, ReadOnlySpan<byte> expected)
    {
        var remaining = source[sizeof(ushort)..];
        JpegMarker marker;
        do
        {
            marker = JpegHeader.ReadMarker(ref remaining);
            _ = JpegHeader.ReadSegment(ref remaining);
        }
        while (marker != JpegMarker.StartOfScan);

        ReadOnlySpan<byte> end = [byte.MaxValue, (byte)JpegMarker.EndOfImage];
        return remaining.EndsWith(end) && remaining[..^sizeof(ushort)].SequenceEqual(expected);
    }

    /// <summary>Generates in-range samples, encodes them and compares all reconstructed values.</summary>
    /// <param name="encoding">The generated dimensions and layout.</param>
    /// <param name="seed">The seed for the generated samples.</param>
    /// <param name="cancellationToken">Cancels reading or writing rows.</param>
    /// <returns>Whether the decoder gives identical geometry and samples.</returns>
    private static bool Roundtrips(JpegLosslessEncoding encoding, int seed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var samples = new ushort[encoding.Size.Width * encoding.Size.Height * encoding.Components];
        var random = new SeededRandom(seed);
        var limit = 1 << encoding.Precision;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)random.Next(limit);
        }

        var writer = new ArrayBufferWriter<byte>();
        JpegLosslessEncoder.EncodeRaw(samples, encoding, writer, cancellationToken);
        var output = new ushort[samples.Length];
        return JpegLossless.DecodeRaw(writer.WrittenSpan, output, cancellationToken) == encoding.Size
            && output.AsSpan().SequenceEqual(samples);
    }

    /// <summary>The layout and input seed of a generated frame.</summary>
    /// <param name="Encoding">The frame dimensions, precision and component count.</param>
    /// <param name="Seed">The seed used to generate sample values.</param>
    private readonly record struct GeneratedSamples(JpegLosslessEncoding Encoding, int Seed);
}
