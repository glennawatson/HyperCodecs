// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks in-place blurring and sharpening of generated images against double-precision references.</summary>
public sealed class ImageBlurFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 200;

    /// <summary>The largest generated side.</summary>
    private const int SideLimit = 20;

    /// <summary>The largest generated deviation, in tenths of a pixel.</summary>
    private const int DeviationTenths = 80;

    /// <summary>Tenths in a pixel.</summary>
    private const float Tenths = 10;

    /// <summary>The largest generated amount, in tenths.</summary>
    private const int AmountTenths = 30;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha in a pixel.</summary>
    private const int AlphaIndex = 3;

    /// <summary>Added before taking the floor so values round to nearest.</summary>
    private const double Half = 0.5;

    /// <summary>Gets generated blurs of random premultiplied images.</summary>
    private static Gen<BlurCase> Blurs { get; } =
        Gen.Select(
            Gen.Select(Gen.Int[1, SideLimit], Gen.Int[1, SideLimit], static (width, height) => new ImageSize(width, height)),
            Gen.Int[1, DeviationTenths],
            Gen.Int[1, AmountTenths],
            Gen.Int,
            static (size, deviation, amount, seed) => new BlurCase(size, deviation / Tenths, amount / Tenths, seed));

    /// <summary>Checks an in-place Gaussian blur matches the two-dimensional weighted sum of the untouched image.</summary>
    [Test]
    public void Gaussian_GeneratedImages_MatchTheReference() =>
        Blurs.Sample(BlurMatches, seed: "1gMd7Tx2vQ8c", iter: Cases, threads: 1);

    /// <summary>Checks an in-place unsharp mask matches moving each pixel away from the reference blur.</summary>
    [Test]
    public void Unsharp_GeneratedImages_MatchTheReference() =>
        Blurs.Sample(SharpenMatches, seed: "5pVa4Ky9wR3d", iter: Cases, threads: 1);

    /// <summary>Checks an in-place box blur matches the exact average of the untouched pixels its box covers inside the image.</summary>
    [Test]
    public void Box_GeneratedImages_MatchTheAverage() =>
        Blurs.Sample(BoxMatches, seed: "8sTq2Wn5bH6e", iter: Cases, threads: 1);

    /// <summary>Box blurs in place and compares with the exact average.</summary>
    /// <param name="blurCase">The case; the deviation rounded up is the reach.</param>
    /// <returns>Whether every channel is within one step.</returns>
    private static bool BoxMatches(BlurCase blurCase)
    {
        var (width, height) = blurCase.Size;
        var reach = (int)Math.Ceiling(blurCase.Deviation);
        var source = RandomPremultiplied(blurCase.Size, blurCase.Seed);
        var result = source.ToArray();
        ImageBlur.Box(result, ImageBufferLayout.Packed(blurCase.Size), reach, CancellationToken.None);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                if (!BoxPixelMatches(source, result, blurCase.Size, new(column, row, reach)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Compares one pixel with the exact average of its box.</summary>
    /// <param name="source">The untouched pixels.</param>
    /// <param name="result">The blurred pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="at">The pixel and the reach.</param>
    /// <returns>Whether every channel is within one step.</returns>
    private static bool BoxPixelMatches(byte[] source, byte[] result, ImageSize size, BoxPixel at)
    {
        var top = Math.Max(0, at.Row - at.Reach);
        var bottom = Math.Min(size.Height - 1, at.Row + at.Reach);
        var left = Math.Max(0, at.Column - at.Reach);
        var right = Math.Min(size.Width - 1, at.Column + at.Reach);
        var count = (double)(bottom - top + 1) * (right - left + 1);
        for (var channel = 0; channel < PixelBytes; channel++)
        {
            double total = 0;
            for (var y = top; y <= bottom; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    total += source[(((y * size.Width) + x) * PixelBytes) + channel];
                }
            }

            var expected = Math.Floor((total / count) + Half);
            if (Math.Abs(result[(((at.Row * size.Width) + at.Column) * PixelBytes) + channel] - expected) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Blurs in place and compares with the reference.</summary>
    /// <param name="blurCase">The case.</param>
    /// <returns>Whether every channel is within one step.</returns>
    private static bool BlurMatches(BlurCase blurCase)
    {
        var source = RandomPremultiplied(blurCase.Size, blurCase.Seed);
        var result = source.ToArray();
        ImageBlur.Gaussian(result, ImageBufferLayout.Packed(blurCase.Size), blurCase.Deviation, CancellationToken.None);
        var expected = ReferenceBlur(source, blurCase.Size, blurCase.Deviation);
        for (var at = 0; at < result.Length; at++)
        {
            if (Math.Abs(result[at] - Rounded(expected, at)) > 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Sharpens in place and compares with moving each pixel away from the reference blur.</summary>
    /// <param name="blurCase">The case.</param>
    /// <returns>Whether every channel is within two steps, one for the blur and one for the move.</returns>
    private static bool SharpenMatches(BlurCase blurCase)
    {
        const double Leeway = 2;
        var source = RandomPremultiplied(blurCase.Size, blurCase.Seed);
        var result = source.ToArray();
        ImageSharpen.Unsharp(result, ImageBufferLayout.Packed(blurCase.Size), blurCase.Deviation, blurCase.Amount, CancellationToken.None);
        var blurred = ReferenceBlur(source, blurCase.Size, blurCase.Deviation);
        var moved = new double[blurred.Length];
        for (var at = 0; at < moved.Length; at++)
        {
            var smooth = Rounded(blurred, at);
            moved[at] = source[at] + (blurCase.Amount * (source[at] - smooth));
        }

        for (var at = 0; at < result.Length; at++)
        {
            // Amounts above one magnify the blur's one-step rounding.
            if (Math.Abs(result[at] - Rounded(moved, at)) > Leeway * Math.Max(1, blurCase.Amount))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Blurs with the same centred, renormalised weights in double precision, without clamping.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="deviation">The standard deviation.</param>
    /// <returns>The unrounded channel values.</returns>
    private static double[] ReferenceBlur(byte[] source, ImageSize size, float deviation) =>
        deviation >= GaussianBoxes.SmallestDeviation ? ReferenceBoxes(source, size, GaussianBoxes.For(deviation)) : ReferenceGaussian(source, size, deviation);

    /// <summary>Blurs with the exact Gaussian weights.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="deviation">The standard deviation.</param>
    /// <returns>The unrounded channel values.</returns>
    private static double[] ReferenceGaussian(byte[] source, ImageSize size, float deviation)
    {
        var table = ImageBlur.GaussianTable(deviation);
        var length = ImageBlur.TableLength(deviation);
        using var across = ResampleAxis.CreateCentred(size.Width, table.AsSpan(0, length));
        using var down = ResampleAxis.CreateCentred(size.Height, table.AsSpan(0, length));
        System.Buffers.ArrayPool<double>.Shared.Return(table);
        var sums = new double[source.Length];
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                for (var y = 0; y < down.Counts[row]; y++)
                {
                    for (var x = 0; x < across.Counts[column]; x++)
                    {
                        var weight = (double)down.Weights[(row * down.Taps) + y] * across.Weights[(column * across.Taps) + x];
                        var from = ((((down.Starts[row] + y) * size.Width) + across.Starts[column] + x) * PixelBytes);
                        var to = ((row * size.Width) + column) * PixelBytes;
                        for (var channel = 0; channel < PixelBytes; channel++)
                        {
                            sums[to + channel] += weight * source[from + channel];
                        }
                    }
                }
            }
        }

        return sums;
    }

    /// <summary>Applies the three boxes across every row and then down every column in double precision, renormalising near the edges.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="boxes">The boxes.</param>
    /// <returns>The unrounded channel values.</returns>
    private static double[] ReferenceBoxes(byte[] source, ImageSize size, GaussianBoxes boxes)
    {
        var values = Array.ConvertAll(source, static value => (double)value);
        foreach (var reach in new[] { boxes.First, boxes.Second, boxes.Third })
        {
            values = ReferenceBox(values, size, reach, PixelBytes, size.Width * PixelBytes);
        }

        foreach (var reach in new[] { boxes.First, boxes.Second, boxes.Third })
        {
            values = ReferenceBox(values, new(size.Height, size.Width), reach, size.Width * PixelBytes, PixelBytes);
        }

        return values;
    }

    /// <summary>Averages every value over a box along one axis.</summary>
    /// <param name="values">The values.</param>
    /// <param name="lines">The length along the axis as the width, and the number of lines as the height.</param>
    /// <param name="reach">The box.</param>
    /// <param name="step">The distance between neighbours along the axis.</param>
    /// <param name="lineStep">The distance between lines.</param>
    /// <returns>The averages.</returns>
    private static double[] ReferenceBox(double[] values, ImageSize lines, BoxReach reach, int step, int lineStep)
    {
        var result = new double[values.Length];
        for (var line = 0; line < lines.Height; line++)
        {
            for (var at = 0; at < lines.Width; at++)
            {
                var first = Math.Max(0, at - reach.Before);
                var last = Math.Min(lines.Width - 1, at + reach.After);
                for (var channel = 0; channel < PixelBytes; channel++)
                {
                    var origin = (line * lineStep) + channel;
                    result[origin + (at * step)] = ReferenceAverage(values, origin + (first * step), step, last - first + 1);
                }
            }
        }

        return result;
    }

    /// <summary>Averages evenly spaced values.</summary>
    /// <param name="values">The values.</param>
    /// <param name="start">The first value's index.</param>
    /// <param name="step">The distance between values.</param>
    /// <param name="count">The number of values.</param>
    /// <returns>The average.</returns>
    private static double ReferenceAverage(double[] values, int start, int step, int count)
    {
        double total = 0;
        for (var index = 0; index < count; index++)
        {
            total += values[start + (index * step)];
        }

        return total / count;
    }

    /// <summary>Rounds one channel the way a premultiplied result is stored: within 0 to 255, colours no greater than alpha.</summary>
    /// <param name="values">The unrounded channel values.</param>
    /// <param name="at">The channel's index.</param>
    /// <returns>The rounded value.</returns>
    private static int Rounded(double[] values, int at)
    {
        var alpha = Math.Clamp(values[at - (at % PixelBytes) + AlphaIndex], 0, byte.MaxValue);
        return (int)Math.Floor(Math.Min(Math.Clamp(values[at], 0, byte.MaxValue), alpha) + Half);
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

    /// <summary>One pixel of a box blur check.</summary>
    /// <param name="Column">The column.</param>
    /// <param name="Row">The row.</param>
    /// <param name="Reach">The box reach.</param>
    private readonly record struct BoxPixel(int Column, int Row, int Reach);

    /// <summary>A generated blur or sharpen.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Deviation">The standard deviation.</param>
    /// <param name="Amount">The sharpening amount.</param>
    /// <param name="Seed">The seed of the pixels.</param>
    private sealed record BlurCase(ImageSize Size, float Deviation, float Amount, int Seed);
}
