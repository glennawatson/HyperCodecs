// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks resampling generated images against a double-precision reference and its invariants.</summary>
public sealed class ImageResampleFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 300;

    /// <summary>The largest generated side.</summary>
    private const int SideLimit = 24;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>Added before taking the floor so values round to nearest.</summary>
    private const double Half = 0.5;

    /// <summary>The index of alpha in a pixel.</summary>
    private const int AlphaIndex = 3;

    /// <summary>Gets generated resamples of random premultiplied images.</summary>
    private static Gen<ResampleCase> Resamples { get; } =
        Gen.Select(
            Gen.Select(Gen.Int[1, SideLimit], Gen.Int[1, SideLimit], static (width, height) => new ImageSize(width, height)),
            Gen.Select(Gen.Int[1, SideLimit], Gen.Int[1, SideLimit], static (width, height) => new ImageSize(width, height)),
            Gen.Int[0, (int)ImageResampleKernel.Lanczos3],
            Gen.Int,
            static (source, result, kernel, seed) => new ResampleCase(source, result, (ImageResampleKernel)kernel, seed));

    /// <summary>Checks each result pixel is within one step of the exact weighted sum, clamped the same way.</summary>
    [Test]
    public void Copy_GeneratedImages_MatchTheReference() =>
        Resamples.Sample(MatchesReference, seed: "6nQe3Rv8sZ1a", iter: Cases, threads: 1);

    /// <summary>Checks a single colour stays that colour at every size and with every curve.</summary>
    [Test]
    public void Copy_UniformImages_StayUniform() =>
        Resamples.Sample(StaysUniform, seed: "2hLc9Wt4uY6b", iter: Cases, threads: 1);

    /// <summary>Resamples a random image and compares every channel with a two-dimensional double-precision sum of the same weights.</summary>
    /// <param name="resampleCase">The case.</param>
    /// <returns>Whether every channel is within one step.</returns>
    private static bool MatchesReference(ResampleCase resampleCase)
    {
        var (sourceSize, resultSize, kernel, seed) = resampleCase;
        var source = RandomPremultiplied(sourceSize, seed);
        var result = Resample(source, sourceSize, resultSize, kernel);
        if (sourceSize == resultSize)
        {
            return result.AsSpan().SequenceEqual(source);
        }

        using var across = ResampleAxis.Create(sourceSize.Width, resultSize.Width, kernel);
        using var down = ResampleAxis.Create(sourceSize.Height, resultSize.Height, kernel);
        for (var row = 0; row < resultSize.Height; row++)
        {
            for (var column = 0; column < resultSize.Width; column++)
            {
                var expected = Reference(source, sourceSize.Width, across, down, new(column, row));
                var at = ((row * resultSize.Width) + column) * PixelBytes;
                for (var channel = 0; channel < PixelBytes; channel++)
                {
                    if (Math.Abs(result[at + channel] - expected[channel]) > 1)
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <summary>Resamples an image of one random premultiplied colour and checks every result pixel is that colour, give or take one step.</summary>
    /// <param name="resampleCase">The case.</param>
    /// <returns>Whether the result is uniform.</returns>
    private static bool StaysUniform(ResampleCase resampleCase)
    {
        var (sourceSize, resultSize, kernel, seed) = resampleCase;
        var colour = RandomPremultiplied(new(1, 1), seed);
        var source = new byte[sourceSize.Width * sourceSize.Height * PixelBytes];
        for (var at = 0; at < source.Length; at += PixelBytes)
        {
            colour.CopyTo(source, at);
        }

        var result = Resample(source, sourceSize, resultSize, kernel);
        for (var at = 0; at < result.Length; at++)
        {
            if (Math.Abs(result[at] - colour[at % PixelBytes]) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Computes one result pixel from every source pixel its weights touch, in double precision, then clamps and rounds.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="width">The source width.</param>
    /// <param name="across">The horizontal weights.</param>
    /// <param name="down">The vertical weights.</param>
    /// <param name="position">The result pixel.</param>
    /// <returns>The expected channels.</returns>
    private static int[] Reference(byte[] source, int width, ResampleAxis across, ResampleAxis down, PixelAt position)
    {
        var sums = new double[PixelBytes];
        var (column, row) = position;
        for (var y = 0; y < down.Counts[row]; y++)
        {
            var rowWeight = down.Weights[(row * down.Taps) + y];
            for (var x = 0; x < across.Counts[column]; x++)
            {
                var weight = rowWeight * across.Weights[(column * across.Taps) + x];
                var at = ((((down.Starts[row] + y) * width) + across.Starts[column] + x) * PixelBytes);
                for (var channel = 0; channel < PixelBytes; channel++)
                {
                    sums[channel] += weight * source[at + channel];
                }
            }
        }

        var alpha = Math.Clamp(sums[AlphaIndex], 0, byte.MaxValue);
        var expected = new int[PixelBytes];
        for (var channel = 0; channel < PixelBytes; channel++)
        {
            expected[channel] = (int)Math.Floor(Math.Min(Math.Clamp(sums[channel], 0, byte.MaxValue), alpha) + Half);
        }

        return expected;
    }

    /// <summary>Resamples into a new buffer.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceSize">The source size.</param>
    /// <param name="resultSize">The result size.</param>
    /// <param name="kernel">The curve.</param>
    /// <returns>The result pixels.</returns>
    private static byte[] Resample(byte[] source, ImageSize sourceSize, ImageSize resultSize, ImageResampleKernel kernel)
    {
        var result = new byte[resultSize.Width * resultSize.Height * PixelBytes];
        ImageResample.Copy(source, ImageBufferLayout.Packed(sourceSize), result, ImageBufferLayout.Packed(resultSize), kernel, CancellationToken.None);
        return result;
    }

    /// <summary>Makes random premultiplied pixels, each colour no greater than its alpha.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The pixels.</returns>
    private static byte[] RandomPremultiplied(ImageSize size, int seed)
    {
        var pixels = new byte[size.Width * size.Height * PixelBytes];
        new SeededRandom(seed).NextBytes(pixels);
        for (var at = 0; at < pixels.Length; at += PixelBytes)
        {
            for (var channel = 0; channel < AlphaIndex; channel++)
            {
                pixels[at + channel] = Math.Min(pixels[at + channel], pixels[at + AlphaIndex]);
            }
        }

        return pixels;
    }

    /// <summary>A result pixel position.</summary>
    /// <param name="Column">The column.</param>
    /// <param name="Row">The row.</param>
    private readonly record struct PixelAt(int Column, int Row);

    /// <summary>A generated resample.</summary>
    /// <param name="Source">The source size.</param>
    /// <param name="Result">The result size.</param>
    /// <param name="Kernel">The curve.</param>
    /// <param name="Seed">The seed of the source pixels.</param>
    private sealed record ResampleCase(ImageSize Source, ImageSize Result, ImageResampleKernel Kernel, int Seed);
}
