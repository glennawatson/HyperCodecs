// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks convolving images with kernels against a double-precision reading of <c>feConvolveMatrix</c>.</summary>
public sealed class ImageConvolutionTests
{
    /// <summary>The generated convolutions.</summary>
    private const int Cases = 600;

    /// <summary>The largest generated image side.</summary>
    private const int LargestSide = 19;

    /// <summary>The largest generated kernel radius.</summary>
    private const int LargestReach = 2;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = 255;

    /// <summary>The allowed difference from the reference, for float sums that land on a rounding boundary.</summary>
    private const int Leeway = 1;

    /// <summary>The middle of a value step.</summary>
    private const double Half = 0.5;

    /// <summary>The largest generated weight.</summary>
    private const int LargestWeight = 4;

    /// <summary>Gets generated convolutions.</summary>
    private static Gen<ConvolutionCase> Convolutions { get; } =
        Gen.Select(Gen.Int[0, LargestReach], Gen.Int[0, LargestReach], Gen.Bool, Gen.Int[0, LargestWeight], Gen.Int, static (across, down, preserve, bias, seed) =>
            new ConvolutionCase(across + across + 1, down + down + 1, preserve, bias / (float)LargestWeight, seed));

    /// <summary>Checks a one-pixel kernel of weight one leaves every pixel as it was.</summary>
    /// <param name="cancellationToken">Cancels the convolution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Apply_IdentityKernel_ChangesNothing(CancellationToken cancellationToken)
    {
        const int Seed = 5;
        const int Side = 9;
        using var frame = ImageFrame.Create(new(Side, Side));
        new SeededRandom(Seed).NextBytes(frame.Pixels);
        ImageAlpha.Premultiply(frame.Pixels, frame.Pixels);
        var before = frame.Pixels.ToArray();
        ImageConvolution.Apply(frame, ImageKernel.Create(1, 1, [1]), cancellationToken);
        await Assert.That(frame.Pixels.SequenceEqual(before)).IsTrue();
    }

    /// <summary>Checks the Sobel kernel gives mid grey on a flat opaque image and keeps it opaque.</summary>
    /// <param name="cancellationToken">Cancels the convolution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Apply_SobelOnFlatImage_GivesMidGrey(CancellationToken cancellationToken)
    {
        const int Side = 5;
        using var frame = ImageFrame.Create(new(Side, Side));
        ImageFill.Fill(frame, ImageRectangle.Cover(frame.Size), new(0x40, 0x40, 0x40, byte.MaxValue), ImageBlendMode.Source, cancellationToken);
        ImageConvolution.Apply(frame, ImageKernels.SobelAcross, cancellationToken);
        await Assert.That(Convert.ToHexString(frame.Pixels[..PixelBytes])).IsEqualTo("808080FF");
    }

    /// <summary>Checks a kernel side that is even is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_EvenSide_Throws() =>
        await Assert.That(static () => ImageKernel.Create(LargestReach, 1, [1, 1])).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks missing and non-finite weights are not accepted as a one-element kernel.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Create_MissingOrNonFiniteWeights_Throws()
    {
        await Assert.That(static () => ImageKernel.Create(1, 1, [])).Throws<ArgumentException>();
        await Assert.That(static () => ImageKernel.Create(1, 1, [float.PositiveInfinity])).Throws<ArgumentException>();
        await Assert.That(static () => ImageKernel.Create(1, 1, [1], new(float.NaN, 0, false))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => ImageKernel.Create(1, 1, [1], new(1, float.NegativeInfinity, false))).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks every generated convolution is within one step of the reference on every channel.</summary>
    [Test]
    public void Apply_GeneratedKernels_MatchTheSpecification() =>
        Convolutions.Sample(Matches, seed: "1cNv5Hq7mLp3", iter: Cases, threads: 1);

    /// <summary>Convolves one generated case and compares it with the reference.</summary>
    /// <param name="convolution">The case.</param>
    /// <returns>Whether every channel is within the leeway.</returns>
    private static bool Matches(ConvolutionCase convolution)
    {
        var random = new SeededRandom(convolution.Seed);
        var size = new ImageSize(random.Next(1, LargestSide + 1), random.Next(1, LargestSide + 1));
        var weights = new float[convolution.Width * convolution.Height];
        for (var tap = 0; tap < weights.Length; tap++)
        {
            weights[tap] = random.Next(-LargestWeight, LargestWeight + 1);
        }

        var kernel = ImageKernel.Create(convolution.Width, convolution.Height, weights, new(0, convolution.Bias, convolution.PreserveAlpha));
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        random.NextBytes(pixels);
        ImageAlpha.Premultiply(pixels, pixels);
        var expected = Reference(pixels, size, kernel);
        ImageConvolution.Apply(pixels, ImageBufferLayout.Packed(size), kernel, CancellationToken.None);
        for (var index = 0; index < pixels.Length; index++)
        {
            if (Math.Abs(pixels[index] - expected[index]) > Leeway)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Convolves by the formula of Filter Effects 15.12, edges repeated, in double precision.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="kernel">The kernel.</param>
    /// <returns>The premultiplied result.</returns>
    private static byte[] Reference(byte[] pixels, ImageSize size, ImageKernel kernel)
    {
        var source = pixels.ToArray();
        if (kernel.PreserveAlpha)
        {
            ImageAlpha.Unpremultiply(source, source);
        }

        var result = new byte[pixels.Length];
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var at = ((y * size.Width) + x) * PixelBytes;
                var sums = Sums(source, size, kernel, x, y);
                Finish(sums, kernel, source[at + AlphaIndex], result.AsSpan(at, PixelBytes));
            }
        }

        if (kernel.PreserveAlpha)
        {
            ImageAlpha.Premultiply(result, result);
        }

        return result;
    }

    /// <summary>Sums the weighted neighbours of one pixel, the kernel turned half a circle.</summary>
    /// <param name="source">The pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="kernel">The kernel.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four channel sums divided by the divisor.</returns>
    private static double[] Sums(byte[] source, ImageSize size, ImageKernel kernel, int x, int y)
    {
        var sums = new double[PixelBytes];
        for (var down = 0; down < kernel.Height; down++)
        {
            for (var across = 0; across < kernel.Width; across++)
            {
                var weight = kernel.Weights[((kernel.Height - 1 - down) * kernel.Width) + (kernel.Width - 1 - across)];
                var sourceX = Math.Clamp(x - (kernel.Width >> 1) + across, 0, size.Width - 1);
                var sourceY = Math.Clamp(y - (kernel.Height >> 1) + down, 0, size.Height - 1);
                var at = ((sourceY * size.Width) + sourceX) * PixelBytes;
                for (var channel = 0; channel < PixelBytes; channel++)
                {
                    sums[channel] += weight * source[at + channel];
                }
            }
        }

        for (var channel = 0; channel < PixelBytes; channel++)
        {
            sums[channel] /= kernel.Divisor;
        }

        return sums;
    }

    /// <summary>Adds the bias, clamps and rounds one pixel.</summary>
    /// <param name="sums">The divided sums.</param>
    /// <param name="kernel">The kernel.</param>
    /// <param name="alpha">The source pixel's alpha, kept when only colour is convolved.</param>
    /// <param name="target">The pixel written.</param>
    private static void Finish(double[] sums, ImageKernel kernel, byte alpha, Span<byte> target)
    {
        var resultAlpha = kernel.PreserveAlpha ? ChannelMax : Math.Clamp(sums[AlphaIndex], 0, ChannelMax);
        for (var channel = 0; channel < AlphaIndex; channel++)
        {
            var bias = kernel.PreserveAlpha ? kernel.Bias * ChannelMax : kernel.Bias * sums[AlphaIndex];
            target[channel] = (byte)Math.Floor(Math.Min(Math.Clamp(sums[channel] + bias, 0, ChannelMax), resultAlpha) + Half);
        }

        target[AlphaIndex] = kernel.PreserveAlpha ? alpha : (byte)Math.Floor(resultAlpha + Half);
    }

    /// <summary>A generated convolution.</summary>
    /// <param name="Width">The kernel columns.</param>
    /// <param name="Height">The kernel rows.</param>
    /// <param name="PreserveAlpha">Whether only colour is convolved.</param>
    /// <param name="Bias">The bias.</param>
    /// <param name="Seed">The seed of the weights and pixels.</param>
    private sealed record ConvolutionCase(int Width, int Height, bool PreserveAlpha, float Bias, int Seed);
}
