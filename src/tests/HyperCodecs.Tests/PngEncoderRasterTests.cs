// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks layout-aware PNG writing from padded and renderer-native input.</summary>
public sealed class PngEncoderRasterTests
{
    /// <summary>The PNG signature length before IHDR.</summary>
    private const int SignatureLength = 8;

    /// <summary>The number of generated raster layouts to exercise.</summary>
    private const int FuzzIterations = 180;

    /// <summary>Checks block continuations in both dense and sparse passes without reading padding.</summary>
    /// <param name="layout">The input pixel layout.</param>
    /// <param name="width">The image width, large enough for a sparse pass to cross a block boundary.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when both scan orders match the intended samples.</returns>
    [Test]
    [Arguments(PngInputLayout.Gray8, 32_771)]
    [Arguments(PngInputLayout.GrayAlpha8, 16_391)]
    [Arguments(PngInputLayout.RedGreenBlue24, 11_003)]
    [Arguments(PngInputLayout.RedGreenBlueAlpha8, 8_203)]
    [Arguments(PngInputLayout.PremultipliedBlueGreenRedAlpha8, 8_203)]
    [Arguments(PngInputLayout.BlueGreenRedUnused8, 11_003)]
    public async Task Encode_WidePaddedRows_PreservesSamplesAcrossBlocks(PngInputLayout layout, int width, CancellationToken cancellationToken)
    {
        const int Height = 17;
        const int Padding = 13;
        const int Seed = 5_237;
        var sample = CreateSample(new(width, Height), layout, Padding, Seed);
        await Assert.That(RoundTrips(sample, interlaced: false, cancellationToken)).IsTrue();
        await Assert.That(RoundTrips(sample, interlaced: true, cancellationToken)).IsTrue();
    }

    /// <summary>Checks all colour types and scan orders over generated dimensions, strides, and channels.</summary>
    /// <param name="interlaced">Whether to encode with Adam7.</param>
    /// <param name="cancellationToken">Cancels sample generation and round trips.</param>
    /// <returns>A task that completes after checking the generated samples.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_GeneratedLayouts_RoundTripsWithExpectedColourType(bool interlaced, CancellationToken cancellationToken)
    {
        const int MaximumDimension = 47;
        const int MaximumPadding = 19;
        const string Seed = "0N0XIzNsQ0O2";
        var dimensions = Gen.Select(Gen.Int[1, MaximumDimension], Gen.Int[1, MaximumDimension], static (width, height) => new ImageSize(width, height));
        var layouts = Gen.Int[(int)PngInputLayout.Gray8, (int)PngInputLayout.BlueGreenRedUnused8].Select(static value => (PngInputLayout)value);
        var tested = 0;
        Gen.Select(dimensions, layouts, Gen.Int[0, MaximumPadding], Gen.Int, CreateSample).Sample(
            sample =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return RoundTrips(sample, interlaced, cancellationToken);
            },
            seed: Seed,
            iter: FuzzIterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Checks that the RGBA overload appends the same PNG with either input contract.</summary>
    /// <param name="interlaced">Whether to use Adam7.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when the PNGs match exactly.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_PackedRedGreenBlueAlpha_MatchesExistingWireOutput(bool interlaced, CancellationToken cancellationToken)
    {
        const int Seed = 2_903;
        var sample = CreateSample(new(0x11, 0x13), PngInputLayout.RedGreenBlueAlpha8, 0, Seed);
        var destination = new ArrayBufferWriter<byte>();
        var packed = new ArrayBufferWriter<byte>();
        destination.Write("prefix"u8);
        packed.Write("prefix"u8);
        PngEncoder.Encode(sample.Pixels, sample.Size, sample.Stride, sample.Layout, interlaced, destination, cancellationToken);
        PngEncoder.Encode(sample.Pixels, sample.Size, interlaced, packed, cancellationToken);
        await Assert.That(destination.WrittenSpan.SequenceEqual(packed.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks that invalid arguments leave the writer untouched.</summary>
    /// <param name="width">The given width.</param>
    /// <param name="height">The given height.</param>
    /// <param name="stride">The given row stride.</param>
    /// <param name="layout">The given input layout.</param>
    /// <param name="parameter">The invalid argument.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the validation error is checked.</returns>
    [Test]
    [Arguments(0, 1, 8, PngInputLayout.RedGreenBlueAlpha8, "size")]
    [Arguments(1, 0, 8, PngInputLayout.RedGreenBlueAlpha8, "size")]
    [Arguments(int.MaxValue, 1, int.MaxValue, PngInputLayout.RedGreenBlue24, "size")]
    [Arguments(3, 1, 8, PngInputLayout.RedGreenBlue24, "stride")]
    [Arguments(1, 1, -1, PngInputLayout.Gray8, "stride")]
    [Arguments(1, 2, int.MaxValue, PngInputLayout.Gray8, "pixels")]
    [Arguments(1, int.MaxValue, int.MaxValue, PngInputLayout.Gray8, "pixels")]
    [Arguments(1, 1, 8, (PngInputLayout)int.MaxValue, "layout")]
    public async Task Encode_InvalidRaster_RejectsBeforeWriting(int width, int height, int stride, PngInputLayout layout, string parameter, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        var error = await Assert.That(() => PngEncoder.Encode([0x12, 0x34, 0x56], new(width, height), stride, layout, interlaced: true, destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(error?.ParamName).IsEqualTo(parameter);
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks cancellation and null output before beginning a layout-aware encode.</summary>
    /// <returns>A task that completes when both guards have been checked.</returns>
    [Test]
    public async Task Encode_NoOutputOrCancelled_RejectsBeforeWriting()
    {
        var destination = new ArrayBufferWriter<byte>();
        var cancellationToken = new CancellationToken(canceled: true);
        var missing = TestArguments.Null<IBufferWriter<byte>>();
        await Assert.That(() => PngEncoder.Encode([0x12], new(1, 1), 1, PngInputLayout.Gray8, interlaced: false, missing, cancellationToken)).Throws<ArgumentNullException>();
        await Assert.That(() => PngEncoder.Encode([0x12], new(1, 1), 1, PngInputLayout.Gray8, interlaced: false, destination, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Encodes and independently checks the header and decoded pixels.</summary>
    /// <param name="sample">The input raster and expected output.</param>
    /// <param name="interlaced">Whether to encode with Adam7.</param>
    /// <param name="cancellationToken">Cancels both codecs.</param>
    /// <returns>Whether the IHDR and decoded samples match.</returns>
    private static bool RoundTrips(RasterSample sample, bool interlaced, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(sample.Pixels, sample.Size, sample.Stride, sample.Layout, interlaced, destination, cancellationToken);
        var position = SignatureLength;
        var chunk = PngChunk.Read(destination.WrittenSpan, ref position, cancellationToken);
        var header = PngHeader.Read(chunk.Data(destination.WrittenSpan));
        var decoded = new byte[sample.Size.RedGreenBlueAlphaByteCount];
        var size = ImageDecoders.Decode(destination.WrittenMemory, decoded, cancellationToken);
        return chunk.Type == PngChunk.Header && header.Color == sample.Color && header.Interlaced == interlaced && size == sample.Size && decoded.AsSpan().SequenceEqual(sample.Expected);
    }

    /// <summary>Creates input rows with arbitrary channels, padding, and no trailing padding.</summary>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="layout">The input layout.</param>
    /// <param name="padding">The byte count between rows.</param>
    /// <param name="seed">The pixel generator seed.</param>
    /// <returns>The padded raster and its expected straight RGBA8 samples.</returns>
    private static RasterSample CreateSample(ImageSize size, PngInputLayout layout, int padding, int seed)
    {
        const int GrayAlpha = 4;
        const int RedGreenBlue = 2;
        const int RedGreenBlueAlpha = 6;
        var color = layout switch
        {
            PngInputLayout.Gray8 => 0,
            PngInputLayout.GrayAlpha8 => GrayAlpha,
            PngInputLayout.RedGreenBlue24 or PngInputLayout.BlueGreenRedUnused8 => RedGreenBlue,
            _ => RedGreenBlueAlpha,
        };
        var pixelBytes = layout switch
        {
            PngInputLayout.Gray8 => 1,
            PngInputLayout.GrayAlpha8 => sizeof(ushort),
            PngInputLayout.RedGreenBlue24 => ImageSize.PixelBytes - 1,
            _ => ImageSize.PixelBytes,
        };
        var active = size.Width * pixelBytes;
        var stride = active + padding;
        var pixels = new byte[((size.Height - 1) * stride) + active];
        new SeededRandom(seed).NextBytes(pixels);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        for (var row = 0; row < size.Height; row++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var input = (row * stride) + (x * pixelBytes);
                var output = ((row * size.Width) + x) * ImageSize.PixelBytes;
                DecodePixel(pixels.AsSpan(input, pixelBytes), expected.AsSpan(output, ImageSize.PixelBytes), layout);
            }
        }

        return new(size, layout, stride, color, pixels, expected);
    }

    /// <summary>Builds the expected RGBA value directly from an input pixel.</summary>
    /// <param name="source">The pixel bytes in input order.</param>
    /// <param name="target">The expected result in RGBA order.</param>
    /// <param name="layout">The input ordering.</param>
    private static void DecodePixel(ReadOnlySpan<byte> source, Span<byte> target, PngInputLayout layout)
    {
        const int Blue = 2;
        const int Alpha = 3;
        switch (layout)
        {
            case PngInputLayout.Gray8 or PngInputLayout.GrayAlpha8:
            {
                target[..Alpha].Fill(source[0]);
                target[Alpha] = layout == PngInputLayout.Gray8 ? byte.MaxValue : source[1];
                break;
            }

            case PngInputLayout.PremultipliedBlueGreenRedAlpha8:
            {
                var alpha = source[Alpha];
                target[0] = Straight(source[Blue], alpha);
                target[1] = Straight(source[1], alpha);
                target[Blue] = Straight(source[0], alpha);
                target[Alpha] = alpha;
                break;
            }

            case PngInputLayout.BlueGreenRedUnused8:
            {
                target[0] = source[Blue];
                target[1] = source[1];
                target[Blue] = source[0];
                target[Alpha] = byte.MaxValue;
                break;
            }

            default:
            {
                source.CopyTo(target);
                target[Alpha] = layout == PngInputLayout.RedGreenBlueAlpha8 ? source[Alpha] : byte.MaxValue;
                break;
            }
        }
    }

    /// <summary>Rounds a straight sample to the nearest 8-bit value or returns black for zero alpha.</summary>
    /// <param name="sample">The premultiplied channel value.</param>
    /// <param name="alpha">The alpha value.</param>
    /// <returns>The expected straight channel value.</returns>
    private static byte Straight(byte sample, byte alpha) => alpha == 0 ? (byte)0 : (byte)Math.Min(byte.MaxValue, Math.Round((sample * (double)byte.MaxValue) / alpha, MidpointRounding.AwayFromZero));

    /// <summary>A generated source and its expected decoded output.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Layout">The byte order.</param>
    /// <param name="Stride">The source row stride.</param>
    /// <param name="Color">The expected PNG colour type.</param>
    /// <param name="Pixels">The source span contents.</param>
    /// <param name="Expected">The expected straight RGBA result.</param>
    private sealed record RasterSample(ImageSize Size, PngInputLayout Layout, int Stride, int Color, byte[] Pixels, byte[] Expected);
}
