// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks affine transforms against quarter turns and a double-precision sampler.</summary>
public sealed class ImageTransformsTests
{
    /// <summary>The generated transforms.</summary>
    private const int Cases = 400;

    /// <summary>The largest generated side.</summary>
    private const int LargestSide = 17;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>A quarter turn in degrees.</summary>
    private const float QuarterTurn = 90;

    /// <summary>The allowed difference from the reference, for float coordinates that land on a rounding boundary.</summary>
    private const int Leeway = 2;

    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = 255;

    /// <summary>The middle of a step.</summary>
    private const double Half = 0.5;

    /// <summary>The Catmull-Rom tension.</summary>
    private const double Tension = 0.5;

    /// <summary>The largest generated scale.</summary>
    private const float LargestScale = 2.5F;

    /// <summary>The smallest generated scale.</summary>
    private const float SmallestScale = 0.4F;

    /// <summary>The degrees in a turn.</summary>
    private const float FullTurn = 360;

    /// <summary>The largest generated skew.</summary>
    private const float LargestSkew = 0.6F;

    /// <summary>The cubic's terms.</summary>
    private const double Two = 2;

    /// <summary>The cubic's three-halves term.</summary>
    private const double ThreeHalves = 1.5;

    /// <summary>The cubic's five-halves term.</summary>
    private const double FiveHalves = 2.5;

    /// <summary>The cubic's tripling term.</summary>
    private const double Three = 3;

    /// <summary>The cubic's fourfold term.</summary>
    private const double Four = 4;

    /// <summary>The bicubic footprint.</summary>
    private const int Taps = 4;

    /// <summary>The index of the third bicubic tap.</summary>
    private const int ThirdTap = 2;

    /// <summary>An eighth of a turn in radians.</summary>
    private const float EighthTurn = 0.7853982F;

    /// <summary>Gets generated transforms.</summary>
    private static Gen<TransformCase> Transforms { get; } =
        Gen.Select(
            Gen.Single[0, FullTurn],
            Gen.Single[SmallestScale, LargestScale],
            Gen.Single[-LargestSkew, LargestSkew],
            Gen.Int[0, (int)ImageSampler.Bicubic],
            Gen.Int,
            static (degrees, scale, skew, sampler, seed) => new TransformCase(degrees, scale, skew, (ImageSampler)sampler, seed));

    /// <summary>Checks a quarter turn with the nearest sampler matches the lossless reorientation exactly.</summary>
    /// <param name="cancellationToken">Cancels the turn.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Rotate_QuarterTurn_MatchesReorient(CancellationToken cancellationToken)
    {
        const int Width = 7;
        const int Height = 4;
        const int Seed = 3;
        using var frame = ImageFrame.Create(new(Width, Height));
        new SeededRandom(Seed).NextBytes(frame.Pixels);
        ImageAlpha.Premultiply(frame.Pixels, frame.Pixels);
        using var turned = ImageTransforms.Rotate(frame, QuarterTurn, ImageSampler.Nearest, cancellationToken);
        using var expected = ImageReorient.ToFrame(frame, ImageRectangle.Cover(frame.Size), ExifOrientation.RightTop, cancellationToken);
        await Assert.That(turned.Size).IsEqualTo(expected.Size);
        await Assert.That(turned.Pixels.SequenceEqual(expected.Pixels)).IsTrue();
    }

    /// <summary>Checks the identity with every sampler leaves the image as it was.</summary>
    /// <param name="sampler">The sampler.</param>
    /// <param name="cancellationToken">Cancels the transform.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageSampler.Nearest)]
    [Arguments(ImageSampler.Bilinear)]
    [Arguments(ImageSampler.Bicubic)]
    public async Task ToFrame_Identity_ChangesNothing(ImageSampler sampler, CancellationToken cancellationToken)
    {
        const int Side = 6;
        const int Seed = 11;
        using var frame = ImageFrame.Create(new(Side, Side));
        new SeededRandom(Seed).NextBytes(frame.Pixels);
        ImageAlpha.Premultiply(frame.Pixels, frame.Pixels);
        using var copy = ImageTransforms.ToFrame(frame, Matrix3x2.Identity, sampler, cancellationToken);
        await Assert.That(copy.Pixels.SequenceEqual(frame.Pixels)).IsTrue();
    }

    /// <summary>Checks the bounds of an eighth turn hold the rotated corners.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_EighthTurn_HoldsTheCorners()
    {
        const int Side = 10;
        const int Expected = 15;
        await Assert.That(ImageTransforms.GetSize(new(Side, Side), Matrix3x2.CreateRotation(EighthTurn))).IsEqualTo(new(Expected, Expected));
    }

    /// <summary>Checks a transform that squashes the image to a line is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Copy_SquashingTransform_Throws() =>
        await Assert.That(static () => Squash()).Throws<ArgumentException>();

    /// <summary>Checks invalid samplers and overlapping pixel buffers are refused before writing.</summary>
    /// <param name="cancellationToken">Cancels the transform.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Copy_UnknownSamplerOrAliasedPixels_Throws(CancellationToken cancellationToken)
    {
        using var source = ImageFrame.Create(new(1, 1));
        const ImageSampler UnknownSampler = (ImageSampler)(-1);
        await Assert.That(() => ImageTransforms.ToFrame(source, Matrix3x2.Identity, UnknownSampler, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageTransforms.Copy(source.Pixels, source.Layout, source.Pixels, source.Layout, Matrix3x2.Identity, ImageSampler.Nearest, cancellationToken))
            .Throws<ArgumentException>();
    }

    /// <summary>Checks every generated transform is within the leeway of a double-precision sampler on every channel.</summary>
    [Test]
    public void ToFrame_GeneratedTransforms_MatchTheReference() =>
        Transforms.Sample(Matches, seed: "4qXr8Tn2wVc6", iter: Cases, threads: 1);

    /// <summary>Checks the nearest sampler with a nearly flat skew at a half-pixel boundary.</summary>
    /// <returns>A task representing the assertion.</returns>
    [Test]
    public async Task Copy_NearHalfPixel_MatchesTheReference()
    {
        const float AlmostFlat = 7.2219994E-17F;
        const int Seed = 24_949;
        await Assert.That(Matches(new(0, 1, AlmostFlat, ImageSampler.Nearest, Seed))).IsTrue();
    }

    /// <summary>Transforms one pixel by a scale that squashes it to a line.</summary>
    private static void Squash()
    {
        var layout = ImageBufferLayout.Packed(new(1, 1));
        ImageTransforms.Copy(new byte[PixelBytes], layout, new byte[PixelBytes], layout, Matrix3x2.CreateScale(1, 0), ImageSampler.Nearest, CancellationToken.None);
    }

    /// <summary>Transforms one generated case and compares it with the reference.</summary>
    /// <param name="transform">The case.</param>
    /// <returns>Whether every channel is within the leeway.</returns>
    private static bool Matches(TransformCase transform)
    {
        var random = new SeededRandom(transform.Seed);
        var size = new ImageSize(random.Next(1, LargestSide + 1), random.Next(1, LargestSide + 1));
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        random.NextBytes(pixels);
        ImageAlpha.Premultiply(pixels, pixels);
        var matrix = Matrix3x2.CreateRotation(transform.Degrees * MathF.PI / (FullTurn / (float)Two))
            * Matrix3x2.CreateScale(transform.Scale)
            * Matrix3x2.CreateSkew(transform.Skew, 0);
        var target = ImageTransforms.GetSize(size, matrix);
        var shifted = matrix * Matrix3x2.CreateTranslation(target.Width * (float)Half, target.Height * (float)Half);
        var result = new byte[target.RedGreenBlueAlphaByteCount];
        ImageTransforms.Copy(pixels, ImageBufferLayout.Packed(size), result, ImageBufferLayout.Packed(target), shifted, transform.Sampler, CancellationToken.None);
        _ = Matrix3x2.Invert(shifted, out var inverse);
        for (var y = 0; y < target.Height; y++)
        {
            // Start at the first pixel centre before stepping across the row. Reordering these terms can round
            // a coordinate to the opposite side of a nearest-neighbour boundary.
            var rowX = (Half * inverse.M11) + ((y + Half) * inverse.M21) + inverse.M31 - Half;
            var rowY = (Half * inverse.M12) + ((y + Half) * inverse.M22) + inverse.M32 - Half;
            for (var x = 0; x < target.Width; x++)
            {
                var expected = Reference(pixels, size, transform.Sampler, rowX + (x * (double)inverse.M11), rowY + (x * (double)inverse.M12));
                if (!Near(result.AsSpan(((y * target.Width) + x) * PixelBytes, PixelBytes), expected))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Checks a pixel is within the leeway of the reference on every channel.</summary>
    /// <param name="actual">The pixel.</param>
    /// <param name="expected">The reference.</param>
    /// <returns>Whether it is.</returns>
    private static bool Near(ReadOnlySpan<byte> actual, double[] expected)
    {
        var alpha = Math.Clamp(expected[PixelBytes - 1], 0, ChannelMax);
        for (var channel = 0; channel < PixelBytes; channel++)
        {
            var limit = channel == PixelBytes - 1 ? ChannelMax : alpha;
            var value = Math.Floor(Math.Clamp(expected[channel], 0, limit) + Half);
            if (Math.Abs(actual[channel] - value) > Leeway)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Samples the source at a point in double precision, transparent outside.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="sampler">The sampler.</param>
    /// <param name="x">The column, centres at whole numbers.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four channels.</returns>
    private static double[] Reference(byte[] pixels, ImageSize size, ImageSampler sampler, double x, double y)
    {
        var sum = new double[PixelBytes];
        if (sampler == ImageSampler.Nearest)
        {
            Add(sum, pixels, size, (int)Math.Floor(x + Half), (int)Math.Floor(y + Half), 1);
            return sum;
        }

        var left = Math.Floor(x);
        var top = Math.Floor(y);
        var across = x - left;
        var down = y - top;
        if (sampler == ImageSampler.Bilinear)
        {
            Add(sum, pixels, size, (int)left, (int)top, (1 - across) * (1 - down));
            Add(sum, pixels, size, (int)left + 1, (int)top, across * (1 - down));
            Add(sum, pixels, size, (int)left, (int)top + 1, (1 - across) * down);
            Add(sum, pixels, size, (int)left + 1, (int)top + 1, across * down);
            return sum;
        }

        for (var row = 0; row < Taps; row++)
        {
            for (var column = 0; column < Taps; column++)
            {
                Add(sum, pixels, size, (int)left - 1 + column, (int)top - 1 + row, CatmullRom(across, column) * CatmullRom(down, row));
            }
        }

        return sum;
    }

    /// <summary>Gets one Catmull-Rom weight.</summary>
    /// <param name="t">The fraction between the second and third pixel.</param>
    /// <param name="tap">Which of the four pixels.</param>
    /// <returns>The weight.</returns>
    private static double CatmullRom(double t, int tap) => tap switch
    {
        0 => Tension * ((-t * t * t) + (Two * t * t) - t),
        1 => (ThreeHalves * t * t * t) - (FiveHalves * t * t) + 1,
        ThirdTap =>Tension * ((-Three * t * t * t) + (Four * t * t) + t),
        _ => Tension * ((t * t * t) - (t * t)),
    };

    /// <summary>Adds a weighted pixel, nothing when it is outside the image.</summary>
    /// <param name="sum">The sum.</param>
    /// <param name="pixels">The pixels.</param>
    /// <param name="size">The size.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="weight">The weight.</param>
    private static void Add(double[] sum, byte[] pixels, ImageSize size, int x, int y, double weight)
    {
        if ((uint)x >= (uint)size.Width || (uint)y >= (uint)size.Height)
        {
            return;
        }

        var at = ((y * size.Width) + x) * PixelBytes;
        for (var channel = 0; channel < PixelBytes; channel++)
        {
            sum[channel] += weight * pixels[at + channel];
        }
    }

    /// <summary>A generated transform.</summary>
    /// <param name="Degrees">The rotation.</param>
    /// <param name="Scale">The scale.</param>
    /// <param name="Skew">The skew across.</param>
    /// <param name="Sampler">The sampler.</param>
    /// <param name="Seed">The seed of the image.</param>
    private sealed record TransformCase(float Degrees, float Scale, float Skew, ImageSampler Sampler, int Seed);
}
