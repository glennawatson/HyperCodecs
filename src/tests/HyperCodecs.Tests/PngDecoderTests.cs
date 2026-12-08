// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG decoding into packed and strided sixteen-bit samples.</summary>
public sealed class PngDecoderTests
{
    /// <summary>The number of samples in each output pixel.</summary>
    private const int RedGreenBlueAlphaChannels = 4;

    /// <summary>The index of the alpha sample.</summary>
    private const int Alpha = RedGreenBlueAlphaChannels - 1;

    /// <summary>Exercises vector groups and tails, Adam7 passes and untouched row padding in all channel orders.</summary>
    /// <param name="layout">The source channel layout.</param>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    /// <returns>A task representing the generated checks.</returns>
    [Test]
    [Arguments(Png16BitLayout.Gray)]
    [Arguments(Png16BitLayout.GrayAlpha)]
    [Arguments(Png16BitLayout.RedGreenBlue)]
    [Arguments(Png16BitLayout.RedGreenBlueAlpha)]
    public async Task DecodeRedGreenBlueAlpha16_GeneratedRows_MatchesEveryChannel(Png16BitLayout layout, CancellationToken cancellationToken)
    {
        const int Iterations = 80;
        const int SideMaximum = 85;
        const int MaximumPadding = 11;
        var dimensions = Gen.Select(Gen.Int[1, SideMaximum], Gen.Int[1, SideMaximum], static (width, height) => new ImageSize(width, height));
        var tested = 0;
        Gen.Select(dimensions, Gen.Int[0, MaximumPadding], Gen.Int, Gen.Bool, Gen.Bool, static (size, pad, seed, wide, interlaced) =>
            new GeneratedRaster(size, pad, seed, wide, interlaced)).Sample(
            raster =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return RoundTrips(raster, layout, cancellationToken);
            },
            seed: "0000007mYRGG",
            iter: Iterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(Iterations);
    }

    /// <summary>Checks that a short stride, undersized buffer and bad signature fail before writing pixels.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task representing the validation checks.</returns>
    [Test]
    public async Task DecodeRedGreenBlueAlpha16_InvalidArguments_DoesNotWrite(CancellationToken cancellationToken)
    {
        const ushort Marker = 0x1234;
        var source = new ArrayBufferWriter<byte>();
        PngEncoder.Encode16([0, 1], new(1, sizeof(ushort)), 1, Png16BitLayout.Gray, interlaced: false, source, cancellationToken);
        ushort[] pixels = [Marker];
        await Assert.That(() => PngDecoder.DecodeRedGreenBlueAlpha16(source.WrittenMemory, pixels, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngDecoder.DecodeRedGreenBlueAlpha16(source.WrittenMemory, pixels, 1, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngDecoder.DecodeRedGreenBlueAlpha16(source.WrittenMemory, pixels, int.MaxValue, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngDecoder.DecodeRedGreenBlueAlpha16(ReadOnlyMemory<byte>.Empty, pixels, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(pixels[0]).IsEqualTo(Marker);
    }

    /// <summary>Checks that the decoder observes an already cancelled operation.</summary>
    /// <returns>A task representing the cancellation check.</returns>
    [Test]
    public async Task DecodeRedGreenBlueAlpha16_PreCancelled_StopsBeforeParsing() =>
        await Assert.That(static () => PngDecoder.DecodeRedGreenBlueAlpha16(ReadOnlyMemory<byte>.Empty, [], new(canceled: true))).Throws<OperationCanceledException>();

    /// <summary>Checks that an oversized scanline pair is detected before requesting scratch storage.</summary>
    /// <returns>A task representing the overflow check.</returns>
    [Test]
    public async Task GetScratchLength_OversizedScanline_ThrowsInvalidData() =>
        await Assert.That(static () => PngStreamingScanlines.GetScratchLength(
            new(new(int.MaxValue, 1), PngHeader.WideDepth, PngHeader.RedGreenBlueAlpha, Interlaced: false),
            PngRowMode.Copy,
            0))
            .Throws<InvalidDataException>();

    /// <summary>Compares input samples with independently expanded native words after decoding.</summary>
    /// <param name="raster">The generated dimensions, spacing and sample precision.</param>
    /// <param name="layout">The input channel order.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the output pixels and padding match.</returns>
    private static bool RoundTrips(GeneratedRaster raster, Png16BitLayout layout, CancellationToken cancellationToken)
    {
        const ushort Marker = 0x0193;
        var channels = (int)layout + 1;
        var samples = BuildSamples(raster, channels);
        var encoded = Encode(raster, layout, channels, samples, cancellationToken);
        var rowSamples = raster.Size.Width * RedGreenBlueAlphaChannels;
        var stride = rowSamples + raster.Padding;
        var output = new ushort[(stride * raster.Size.Height) - raster.Padding];
        output.AsSpan().Fill(Marker);
        if (PngDecoder.DecodeRedGreenBlueAlpha16(encoded, output, stride, cancellationToken) != raster.Size)
        {
            return false;
        }

        for (var y = 0; y < raster.Size.Height; y++)
        {
            var source = samples.AsSpan(y * raster.Size.Width * channels, raster.Size.Width * channels);
            var target = output.AsSpan(y * stride, rowSamples);
            if (!PixelsMatch(source, target, channels) || (y != raster.Size.Height - 1 && output.AsSpan((y * stride) + rowSamples, raster.Padding).ContainsAnyExcept(Marker)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks native red, green, blue and alpha words in their exact positions.</summary>
    /// <param name="source">The original sample row.</param>
    /// <param name="target">The decoded RGBA16 row.</param>
    /// <param name="channels">The channel count of the original samples.</param>
    /// <returns>Whether all pixels match the independently expanded samples.</returns>
    private static bool PixelsMatch(ReadOnlySpan<ushort> source, ReadOnlySpan<ushort> target, int channels)
    {
        const int GrayAlphaChannels = 2;
        const int Blue = 2;
        while (!source.IsEmpty)
        {
            var expectedGreen = source[channels < Alpha ? 0 : 1];
            var expectedBlue = source[channels < Alpha ? 0 : Blue];
            var expectedAlpha = channels switch
            {
                GrayAlphaChannels => source[1],
                RedGreenBlueAlphaChannels => source[Alpha],
                _ => ushort.MaxValue,
            };
            if (target[0] != source[0] || target[1] != expectedGreen || target[Blue] != expectedBlue || target[Alpha] != expectedAlpha)
            {
                return false;
            }

            source = source[channels..];
            target = target[RedGreenBlueAlphaChannels..];
        }

        return true;
    }

    /// <summary>Creates samples with independently generated high and low bytes.</summary>
    /// <param name="raster">The generated raster parameters.</param>
    /// <param name="channels">The number of samples per pixel.</param>
    /// <returns>The original samples in packed row order.</returns>
    private static ushort[] BuildSamples(GeneratedRaster raster, int channels)
    {
        const int ByteScale = 0x101;
        var samples = new ushort[raster.Size.Width * raster.Size.Height * channels];
        var random = new SeededRandom(raster.Seed);
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = raster.Wide
                ? (ushort)random.Next(ushort.MaxValue + 1)
                : (ushort)(random.Next(byte.MaxValue + 1) * ByteScale);
        }

        return samples;
    }

    /// <summary>Creates a PNG with a source channel layout and precision matching the generated samples.</summary>
    /// <param name="raster">The image parameters.</param>
    /// <param name="layout">The channel layout.</param>
    /// <param name="channels">The number of source samples per pixel.</param>
    /// <param name="samples">The packed source samples.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The encoded PNG bytes.</returns>
    private static ReadOnlyMemory<byte> Encode(GeneratedRaster raster, Png16BitLayout layout, int channels, ushort[] samples, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        if (raster.Wide)
        {
            PngEncoder.Encode16(samples, raster.Size, raster.Size.Width * channels, layout, raster.Interlaced, writer, cancellationToken);
        }
        else
        {
            var narrow = Array.ConvertAll(samples, static value => (byte)value);
            var narrowLayout = layout switch
            {
                Png16BitLayout.Gray => PngInputLayout.Gray8,
                Png16BitLayout.GrayAlpha => PngInputLayout.GrayAlpha8,
                Png16BitLayout.RedGreenBlue => PngInputLayout.RedGreenBlue24,
                _ => PngInputLayout.RedGreenBlueAlpha8,
            };
            PngEncoder.Encode(narrow, raster.Size, raster.Size.Width * channels, narrowLayout, raster.Interlaced, writer, cancellationToken);
        }

        return writer.WrittenMemory;
    }

    /// <summary>The dimensions, sample precision and input scan order for a generated PNG.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Padding">The unused words between output rows.</param>
    /// <param name="Seed">The seed for the sample values.</param>
    /// <param name="Wide">Whether the PNG stores sixteen-bit samples.</param>
    /// <param name="Interlaced">Whether to write Adam7 passes.</param>
    private readonly record struct GeneratedRaster(ImageSize Size, int Padding, int Seed, bool Wide, bool Interlaced);
}
