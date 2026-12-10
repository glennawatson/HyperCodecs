// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks shadows, vignettes and masks against values worked out in double precision.</summary>
public sealed class ImageEffectsTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 300;

    /// <summary>The largest generated side.</summary>
    private const int LargestSide = 70;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of alpha.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = 255;

    /// <summary>Half, for pixel centres and rounding.</summary>
    private const double Half = 0.5;

    /// <summary>The allowed rounding difference.</summary>
    private const int Leeway = 1;

    /// <summary>The smooth step's square term's coefficient.</summary>
    private const double StepSquare = 3;

    /// <summary>The smooth step's cubic term's coefficient.</summary>
    private const double StepCubic = 2;

    /// <summary>The first xorshift step.</summary>
    private const int FirstShift = 13;

    /// <summary>The second xorshift step.</summary>
    private const int SecondShift = 17;

    /// <summary>The third xorshift step.</summary>
    private const int ThirdShift = 5;

    /// <summary>Gets generated vignettes on generated sizes.</summary>
    private static Gen<VignetteCase> Vignettes { get; } =
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.Single[0, 1], Gen.Single[0, 1], Gen.Single[0, 1], NewVignette);

    /// <summary>Gets generated masks.</summary>
    private static Gen<MaskCase> Masks { get; } =
        Gen.Select(Gen.Int[1, LargestSide], Gen.Int[1, LargestSide], Gen.UInt, Gen.UInt, static (width, height, frame, mask) => new MaskCase(new(width, height), frame, mask));

    /// <summary>Checks an unblurred shadow of an opaque square lands at its offset in the shadow colour.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DrawShadow_NoBlur_LandsAtTheOffset(CancellationToken cancellationToken)
    {
        const int Side = 12;
        const int Square = 4;
        const int At = 3;
        const int Offset = 2;
        using var destination = ImageFrame.Create(new(Side, Side));
        using var layer = ImageFrame.Create(new(Square, Square));
        layer.Pixels.Fill(byte.MaxValue);
        ImageEffects.DrawShadow(destination, layer, At, At, new(Offset, Offset, 0, new(0, 0, 0, byte.MaxValue)), cancellationToken);
        await Assert.That(Alpha(destination, At + Offset, At + Offset, Side)).IsEqualTo(byte.MaxValue);
        await Assert.That(Alpha(destination, At, At, Side)).IsEqualTo((byte)0);
        await Assert.That(destination.Pixels[(((At + Offset) * Side) + At + Offset) * PixelBytes]).IsEqualTo((byte)0);
    }

    /// <summary>Checks a blurred glow spreads past the layer's edge and keeps about the same total alpha.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DrawShadow_Blurred_SpreadsAndKeepsItsWeight(CancellationToken cancellationToken)
    {
        const int Side = 40;
        const int Square = 8;
        const int At = 16;
        const float Deviation = 2;
        const double Tolerance = 0.03;
        using var destination = ImageFrame.Create(new(Side, Side));
        using var layer = ImageFrame.Create(new(Square, Square));
        layer.Pixels.Fill(byte.MaxValue);
        ImageEffects.DrawShadow(destination, layer, At, At, new(0, 0, Deviation, new(byte.MaxValue, 0, 0, byte.MaxValue)), cancellationToken);
        var total = 0L;
        for (var index = AlphaIndex; index < destination.Pixels.Length; index += PixelBytes)
        {
            total += destination.Pixels[index];
        }

        await Assert.That(Alpha(destination, At - 1, At + (Square >> 1), Side)).IsGreaterThan((byte)0);
        await Assert.That(Math.Abs(total - (Square * Square * ChannelMax)) / (Square * Square * ChannelMax)).IsLessThan(Tolerance);
    }

    /// <summary>Checks every generated vignette matches the smooth step worked out in double precision, and leaves alpha alone.</summary>
    [Test]
    public void Vignette_Generated_MatchesTheSmoothStep() =>
        Vignettes.Sample(VignetteMatches, seed: "9hTe4Rz1mWc6", iter: Cases, threads: 1);

    /// <summary>Checks every generated mask multiplies each channel by the mask's alpha, rounded to nearest.</summary>
    [Test]
    public void Mask_Generated_MultipliesByTheMaskAlpha() =>
        Masks.Sample(MaskMatches, seed: "1kPv7Xa3nBd5", iter: Cases, threads: 1);

    /// <summary>Checks a mask of another size is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Mask_OtherSize_Throws()
    {
        using var frame = ImageFrame.Create(new(1, 1));
        using var mask = ImageFrame.Create(new(1, PixelBytes));
        await Assert.That(() => ImageEffects.Mask(frame, mask, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Makes a generated vignette case, ordering the two shares.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="first">One share.</param>
    /// <param name="second">The other share.</param>
    /// <param name="strength">The strength.</param>
    /// <returns>The case.</returns>
    private static VignetteCase NewVignette(int width, int height, float first, float second, float strength) =>
        new(new(width, height), new(MathF.Min(first, second), MathF.Max(first, second), strength));

    /// <summary>Applies one vignette to opaque white and compares each pixel with the double-precision smooth step.</summary>
    /// <param name="vignetteCase">The case.</param>
    /// <returns>Whether every pixel matches.</returns>
    private static bool VignetteMatches(VignetteCase vignetteCase)
    {
        var (size, vignette) = vignetteCase;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(byte.MaxValue);
        ImageEffects.Vignette(pixels, ImageBufferLayout.Packed(size), vignette, CancellationToken.None);
        var centreX = size.Width * Half;
        var centreY = size.Height * Half;
        var corner = Math.Sqrt((centreX * centreX) + (centreY * centreY));
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var across = x + Half - centreX;
                var down = y + Half - centreY;
                var t = Step(Math.Sqrt((across * across) + (down * down)) / corner, vignette);
                var expected = ChannelMax - (t * t * (StepSquare - (StepCubic * t)) * vignette.Strength * ChannelMax);
                var at = ((y * size.Width) + x) * PixelBytes;
                if (Math.Abs(pixels[at] - expected) > Leeway || pixels[at + AlphaIndex] != byte.MaxValue)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets how far along a vignette's ramp a distance lies.</summary>
    /// <param name="distance">The distance from the centre, in corner distances.</param>
    /// <param name="vignette">The vignette.</param>
    /// <returns>From 0 inside the inner circle to 1 at the outer circle and beyond.</returns>
    private static double Step(double distance, ImageVignette vignette)
    {
        var ramp = vignette.Outer - (double)vignette.Inner;
        if (ramp > 0)
        {
            return Math.Clamp((distance - vignette.Inner) / ramp, 0, 1);
        }

        return distance > vignette.Inner ? 1 : 0;
    }

    /// <summary>Masks one frame and compares every channel.</summary>
    /// <param name="maskCase">The case.</param>
    /// <returns>Whether every channel matches.</returns>
    private static bool MaskMatches(MaskCase maskCase)
    {
        using var frame = Pixels(maskCase.Size, maskCase.FrameSeed);
        using var mask = Pixels(maskCase.Size, maskCase.MaskSeed);
        var before = frame.Pixels.ToArray();
        ImageEffects.Mask(frame, mask, CancellationToken.None);
        for (var index = 0; index < before.Length; index++)
        {
            var amount = mask.Pixels[(index & ~AlphaIndex) + AlphaIndex];
            if (frame.Pixels[index] != (byte)Math.Round(before[index] * amount / ChannelMax))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Makes a frame of valid premultiplied pixels from a seed.</summary>
    /// <param name="size">The size.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The frame.</returns>
    private static ImageFrame Pixels(ImageSize size, uint seed)
    {
        var straight = new byte[size.RedGreenBlueAlphaByteCount];
        var state = seed | 1;
        for (var index = 0; index < straight.Length; index++)
        {
            state ^= state << FirstShift;
            state ^= state >> SecondShift;
            state ^= state << ThirdShift;
            straight[index] = (byte)state;
        }

        return ImageFrame.FromStraight(straight, size, CancellationToken.None);
    }

    /// <summary>Reads a pixel's alpha.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="width">The frame width.</param>
    /// <returns>The alpha.</returns>
    private static byte Alpha(ImageFrame frame, int x, int y, int width) => frame.Pixels[(((y * width) + x) * PixelBytes) + AlphaIndex];

    /// <summary>A generated vignette.</summary>
    /// <param name="Size">The image size.</param>
    /// <param name="Vignette">The vignette.</param>
    private sealed record VignetteCase(ImageSize Size, ImageVignette Vignette);

    /// <summary>A generated mask.</summary>
    /// <param name="Size">The size.</param>
    /// <param name="FrameSeed">The frame's seed.</param>
    /// <param name="MaskSeed">The mask's seed.</param>
    private sealed record MaskCase(ImageSize Size, uint FrameSeed, uint MaskSeed);
}
