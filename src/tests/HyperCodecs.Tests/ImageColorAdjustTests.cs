// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks colour adjustments on premultiplied pixels.</summary>
public sealed class ImageColorAdjustTests
{
    /// <summary>The byte that marks row padding the adjustment must not touch.</summary>
    private const byte Untouched = 0x5A;

    /// <summary>A factor that halves.</summary>
    private const float Half = 0.5F;

    /// <summary>A factor that doubles.</summary>
    private const float Twice = 2F;

    /// <summary>An opaque orange pixel, alpha last.</summary>
    private const string OpaqueOrange = "C86432FF";

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>A width of two pixels.</summary>
    private const int TwoPixels = 2;

    /// <summary>A hue rotation that is not a whole turn.</summary>
    private const float SomeDegrees = 77F;

    /// <summary>Checks halving brightness halves each colour of an opaque pixel.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Apply_HalfBrightness_HalvesOpaqueColours(CancellationToken cancellationToken) =>
        await Assert.That(Adjust(OpaqueOrange, ImageColorFilters.Brightness(Half), cancellationToken)).IsEqualTo("643219FF");

    /// <summary>Checks a full invert of a half-transparent pixel inverts its straight colour and keeps it premultiplied.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Apply_FullInvert_InvertsTheStraightColour(CancellationToken cancellationToken) =>
        await Assert.That(Adjust("050A0F80", ImageColorFilters.Invert(1), cancellationToken)).IsEqualTo("7B767180");

    /// <summary>Checks halving opacity halves alpha and every premultiplied colour.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Apply_HalfOpacity_HalvesAlphaAndColour(CancellationToken cancellationToken) =>
        await Assert.That(Adjust(OpaqueOrange, ImageColorFilters.Opacity(Half), cancellationToken)).IsEqualTo("64321980");

    /// <summary>Checks full grayscale makes the three colours equal.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Apply_FullGrayscale_MakesTheColoursEqual(CancellationToken cancellationToken)
    {
        var pixel = Convert.FromHexString(Adjust(OpaqueOrange, ImageColorFilters.Grayscale(1), cancellationToken));
        using (Assert.Multiple())
        {
            // 0.2126 × 200 + 0.7152 × 100 + 0.0722 × 50 = 117.65, with the Rec. 709 weights Filter Effects 13.1.1 gives for grayscale.
            await Assert.That(pixel[0]).IsEqualTo((byte)0x76);
            await Assert.That(pixel[1]).IsEqualTo(pixel[0]);
            await Assert.That(pixel[2]).IsEqualTo(pixel[0]);
        }
    }

    /// <summary>Checks doubling brightness stops each colour at the pixel's alpha, so the result stays premultiplied.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the pixel is verified.</returns>
    [Test]
    public async Task Apply_DoubleBrightness_StopsColoursAtAlpha(CancellationToken cancellationToken) =>
        await Assert.That(Adjust("70301080", ImageColorFilters.Brightness(Twice), cancellationToken)).IsEqualTo("80602080");

    /// <summary>Checks an adjustment leaves row padding alone and changes every pixel.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the buffer is verified.</returns>
    [Test]
    public async Task Apply_PaddedRows_LeavesThePaddingAlone(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 3;
        const int Padding = 12;
        const int Stride = (Width * PixelBytes) + Padding;
        var pixels = new byte[Stride * Height];
        pixels.AsSpan().Fill(Untouched);
        for (var row = 0; row < Height; row++)
        {
            pixels.AsSpan(row * Stride, Width * PixelBytes).Fill(byte.MaxValue);
        }

        ImageColorAdjust.Apply(pixels, new(new(Width, Height), Stride), ImageColorFilters.Invert(1), cancellationToken);
        using (Assert.Multiple())
        {
            for (var row = 0; row < Height; row++)
            {
                await Assert.That(pixels.AsSpan((row * Stride) + (Width * PixelBytes), Padding).ContainsAnyExcept(Untouched)).IsFalse();
                await Assert.That(Convert.ToHexString(pixels, row * Stride, PixelBytes)).IsEqualTo("000000FF");
            }
        }
    }

    /// <summary>Checks combining with the identity on either side changes nothing.</summary>
    /// <returns>A task that completes when the matrices are verified.</returns>
    [Test]
    public async Task Then_Identity_KeepsTheMatrix()
    {
        var hue = ImageColorFilters.HueRotate(SomeDegrees);
        using (Assert.Multiple())
        {
            await Assert.That(ImageColorMatrix.Identity.Then(hue)).IsEqualTo(hue);
            await Assert.That(hue.Then(ImageColorMatrix.Identity)).IsEqualTo(hue);
            await Assert.That(ImageColorFilters.Brightness(1).IsIdentity).IsTrue();
        }
    }

    /// <summary>Checks a combined matrix matches the two adjustments applied one after the other, within one step per pass.</summary>
    /// <param name="cancellationToken">Cancels the adjustments.</param>
    /// <returns>A task that completes when the pixels are verified.</returns>
    [Test]
    public async Task Then_TwoAdjustments_MatchesApplyingThemInTurn(CancellationToken cancellationToken)
    {
        var sepia = ImageColorFilters.Sepia(Half);
        var contrast = ImageColorFilters.Contrast(Twice);
        var combined = Convert.FromHexString(Adjust("40806080", sepia.Then(contrast), cancellationToken));
        var inTurn = Convert.FromHexString(Adjust(Adjust("40806080", sepia, cancellationToken), contrast, cancellationToken));
        using (Assert.Multiple())
        {
            for (var channel = 0; channel < combined.Length; channel++)
            {
                await Assert.That(Math.Abs(combined[channel] - inTurn[channel])).IsLessThanOrEqualTo((int)Twice);
            }
        }
    }

    /// <summary>Checks the filters refuse amounts that are not numbers or are negative.</summary>
    /// <returns>A task that completes when the checks are verified.</returns>
    [Test]
    public async Task Filters_InvalidAmounts_Throw()
    {
        using (Assert.Multiple())
        {
            await Assert.That(static () => ImageColorFilters.Brightness(-1)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(static () => ImageColorFilters.Contrast(float.NaN)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(static () => ImageColorFilters.Saturation(float.PositiveInfinity)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(static () => ImageColorFilters.Sepia(float.NaN)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Checks a layout larger than its buffer is refused before any pixel changes.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the check is verified.</returns>
    [Test]
    public async Task Apply_LayoutLargerThanTheBuffer_Throws(CancellationToken cancellationToken) =>
        await Assert.That(() => ImageColorAdjust.Apply(new byte[PixelBytes], ImageBufferLayout.Packed(new(TwoPixels, 1)), ImageColorFilters.Invert(1), cancellationToken))
            .Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks the frame overload leaves an opaque red pixel unchanged with the identity matrix.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Apply_FrameIdentity_ChangesNothing(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(1, 1));
        Convert.FromHexString("FF0000FF").CopyTo(frame.Pixels);
        ImageColorAdjust.Apply(frame, ImageColorMatrix.Identity, cancellationToken);
        await Assert.That(Convert.ToHexString(frame.Pixels)).IsEqualTo("FF0000FF");
    }

    /// <summary>Checks a hand-built matrix with an alpha factor above one or a value that is not a number is refused, since either would wrap or differ by processor.</summary>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>A task that completes when the checks are verified.</returns>
    [Test]
    public async Task Apply_UnusableMatrix_Throws(CancellationToken cancellationToken)
    {
        var doubled = ImageColorMatrix.Identity with { Alpha = TwoPixels };
        var broken = ImageColorMatrix.Identity with { Red = new(float.NaN, 0, 0, 0) };
        using (Assert.Multiple())
        {
            await Assert.That(() => ImageColorAdjust.Apply(new byte[PixelBytes], ImageBufferLayout.Packed(new(1, 1)), doubled, cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => ImageColorAdjust.Apply(new byte[PixelBytes], ImageBufferLayout.Packed(new(1, 1)), broken, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Adjusts one pixel written in hex.</summary>
    /// <param name="hex">The premultiplied pixel, alpha last.</param>
    /// <param name="matrix">The adjustment.</param>
    /// <param name="cancellationToken">Cancels the adjustment.</param>
    /// <returns>The adjusted pixel in hex.</returns>
    private static string Adjust(string hex, in ImageColorMatrix matrix, CancellationToken cancellationToken)
    {
        var pixel = Convert.FromHexString(hex);
        ImageColorAdjust.Apply(pixel, ImageBufferLayout.Packed(new(1, 1)), matrix, cancellationToken);
        return Convert.ToHexString(pixel);
    }
}
