// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks building and applying tone tables and counting histograms.</summary>
public sealed class ImageToneTests
{
    /// <summary>The middle value.</summary>
    private const byte Middle = 128;

    /// <summary>A quarter value.</summary>
    private const byte Quarter = 64;

    /// <summary>Three quarters.</summary>
    private const byte ThreeQuarters = 192;

    /// <summary>The generated curves.</summary>
    private const int Cases = 2_000;

    /// <summary>The fewest points a curve takes, and the pixels in the histogram frame.</summary>
    private const int Pair = 2;

    /// <summary>The most generated points.</summary>
    private const int MostPoints = 8;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>A gamma that maps a quarter to a half.</summary>
    private const double SquareRootGamma = 2;

    /// <summary>The index of blue.</summary>
    private const int BlueIndex = 2;

    /// <summary>Gets generated curve points with distinct increasing inputs.</summary>
    private static Gen<ImageCurvePoint[]> CurvePoints { get; } =
        Gen.Int[Pair, MostPoints]
            .SelectMany(static count => Gen.Select(Gen.Byte.Array[count], Gen.Byte.Array[count], Points))
            .Where(static points => points.Length >= Pair);

    /// <summary>Checks each built table's values at known points.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Tables_KnownValues_MatchTheirDefinitions()
    {
        var levels = ImageTones.Levels(Quarter, ThreeQuarters, 1, 0, byte.MaxValue);
        var posterized = ImageTones.Posterize(Pair);
        var threshold = ImageTones.Threshold(Middle);
        await Assert.That(ImageTones.Invert.Red[0]).IsEqualTo(byte.MaxValue);
        await Assert.That(levels.Green[Quarter]).IsEqualTo((byte)0);
        await Assert.That(levels.Green[Middle]).IsEqualTo(Middle);
        await Assert.That(levels.Green[ThreeQuarters]).IsEqualTo(byte.MaxValue);
        await Assert.That(posterized.Blue[Quarter]).IsEqualTo((byte)0);
        await Assert.That(posterized.Blue[ThreeQuarters]).IsEqualTo(byte.MaxValue);
        await Assert.That(threshold.Red[Middle - 1]).IsEqualTo((byte)0);
        await Assert.That(threshold.Red[Middle]).IsEqualTo(byte.MaxValue);
        await Assert.That(ImageTones.Gamma(1).IsIdentity).IsTrue();
        await Assert.That(ImageTones.Gamma(SquareRootGamma).Red[Quarter]).IsEqualTo(Middle);
    }

    /// <summary>Checks combining a table with its opposite twice gives the identity.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Then_InvertTwice_IsIdentity() =>
        await Assert.That(ImageTones.Invert.Then(ImageTones.Invert).IsIdentity).IsTrue();

    /// <summary>Checks a table is applied to straight colour, so a half-clear pixel keeps its alpha and its colour is inverted.</summary>
    /// <param name="cancellationToken">Cancels the tone.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Apply_InvertHalfClear_InvertsTheStraightColour(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(1, 1));
        ImageFill.Fill(frame, new(0, 0, 1, 1), new(byte.MaxValue, 0, 0, Middle), ImageBlendMode.Source, cancellationToken);
        ImageTone.Apply(frame, ImageTones.Invert, cancellationToken);
        await Assert.That(Convert.ToHexString(frame.Pixels)).IsEqualTo("00808080");
    }

    /// <summary>Checks that an identity tone table preserves the premultiplied channels exactly.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Apply_Identity_PreservesThePixel(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(1, 1));
        Convert.FromHexString("473D1780").CopyTo(frame.Pixels);
        ImageTone.Apply(frame, ImageTones.Gamma(1), cancellationToken);
        await Assert.That(Convert.ToHexString(frame.Pixels)).IsEqualTo("473D1780");
    }

    /// <summary>Checks there is no nonzero percentile to report without counted pixels.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Percentile_EmptyHistogram_ReturnsZero()
    {
        var histogram = new ImageHistogram();
        await Assert.That(ImageHistogram.Percentile(histogram.Red, 1)).IsEqualTo(0);
    }

    /// <summary>Checks unusable arguments are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Builders_UnusableArguments_Throw()
    {
        await Assert.That(static () => ImageTones.Levels(Middle, Middle, 1, 0, byte.MaxValue)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageTones.Gamma(0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageTones.Posterize(1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageTones.Curve([new(Middle, 0), new(Middle, 1)])).Throws<ArgumentException>();
        await Assert.That(static () => ImageToneTable.Create(new byte[1])).Throws<ArgumentException>();
    }

    /// <summary>Checks every generated curve passes through its points, is flat outside them, and never leaves the range of the two points around each value.</summary>
    [Test]
    public void Curve_GeneratedPoints_NeverOvershoot() =>
        CurvePoints.Sample(static points => StaysBetween(points, ImageTones.Curve(points).Red), seed: "5mVc1Xq9rTb2", iter: Cases, threads: 1);

    /// <summary>Checks a histogram counts straight values and luminosity, and the percentile and auto levels read it.</summary>
    /// <param name="cancellationToken">Cancels the count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Histogram_TwoGreys_CountsAndStretches(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(Pair, 1));
        ImageFill.Fill(frame, new(0, 0, 1, 1), new(Quarter, Quarter, Quarter, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        ImageFill.Fill(frame, new(1, 0, 1, 1), new(ThreeQuarters, ThreeQuarters, ThreeQuarters, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        var histogram = new ImageHistogram();
        histogram.Count(frame, cancellationToken);
        var stretch = ImageTones.AutoLevels(histogram, 0);
        await Assert.That(histogram.Total).IsEqualTo((long)Pair);
        await Assert.That(histogram.Red[Quarter]).IsEqualTo(1L);
        await Assert.That(histogram.Luminosity[ThreeQuarters]).IsEqualTo(1L);
        await Assert.That(histogram.Alpha[byte.MaxValue]).IsEqualTo((long)Pair);
        await Assert.That(ImageHistogram.Percentile(histogram.Green, 1)).IsEqualTo((int)ThreeQuarters);
        await Assert.That(stretch.Red[Quarter]).IsEqualTo((byte)0);
        await Assert.That(stretch.Red[ThreeQuarters]).IsEqualTo(byte.MaxValue);
        histogram.Clear();
        await Assert.That(histogram.Total).IsEqualTo(0L);
    }

    /// <summary>Checks applying a table to frames of many widths matches converting each pixel through straight colour by hand.</summary>
    /// <param name="cancellationToken">Cancels the tone.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Apply_ManyWidths_MatchesPerPixelConversion(CancellationToken cancellationToken)
    {
        const int Seed = 17;
        const int Widest = 300;
        var table = ImageTones.Curve([new(0, byte.MaxValue), new(Middle, Quarter), new(byte.MaxValue, Middle)]);
        var random = new SeededRandom(Seed);
        var same = true;
        for (var width = 1; width <= Widest; width += Seed)
        {
            using var frame = ImageFrame.Create(new(width, 1));
            random.NextBytes(frame.Pixels);
            ImageAlpha.Premultiply(frame.Pixels, frame.Pixels);
            var expected = frame.Pixels.ToArray();
            for (var at = 0; at < expected.Length; at += PixelBytes)
            {
                var pixel = expected.AsSpan(at, PixelBytes);
                ImageAlpha.Unpremultiply(pixel, pixel);
                pixel[0] = table.Red[pixel[0]];
                pixel[1] = table.Green[pixel[1]];
                pixel[BlueIndex] = table.Blue[pixel[BlueIndex]];
                ImageAlpha.Premultiply(pixel, pixel);
            }

            ImageTone.Apply(frame, table, cancellationToken);
            same &= frame.Pixels.SequenceEqual(expected);
        }

        await Assert.That(same).IsTrue();
    }

    /// <summary>Checks a curve's lookup hits each point, is flat outside them, and stays between the two points around each value.</summary>
    /// <param name="points">The points.</param>
    /// <param name="lookup">The lookup.</param>
    /// <returns>Whether every value is in range.</returns>
    private static bool StaysBetween(ImageCurvePoint[] points, ReadOnlySpan<byte> lookup)
    {
        for (var value = 0; value < lookup.Length; value++)
        {
            var after = Array.FindIndex(points, point => point.Input >= value);
            if (after <= 0 || points[after].Input == value)
            {
                if (lookup[value] != (after < 0 ? points[^1].Output : points[after].Output))
                {
                    return false;
                }

                continue;
            }

            var low = Math.Min(points[after - 1].Output, points[after].Output);
            var high = Math.Max(points[after - 1].Output, points[after].Output);
            if (lookup[value] < low || lookup[value] > high)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Turns generated bytes into points with distinct increasing inputs.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="outputs">The outputs.</param>
    /// <returns>The points.</returns>
    private static ImageCurvePoint[] Points(byte[] inputs, byte[] outputs)
    {
        var distinct = inputs.Distinct().Order().ToArray();
        return [.. distinct.Select((input, index) => new ImageCurvePoint(input, outputs[index]))];
    }
}
