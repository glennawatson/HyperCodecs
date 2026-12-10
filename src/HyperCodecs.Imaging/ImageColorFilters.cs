// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>
/// Builds the common colour adjustments as <see cref="ImageColorMatrix"/> values, with the definitions the W3C Filter Effects
/// specification gives for the CSS filter functions. Combine them with <see cref="ImageColorMatrix.Then"/>.
/// </summary>
public static class ImageColorFilters
{
    /// <summary>The red weight of luminance the Filter Effects specification uses.</summary>
    private const float LumaRed = 0.213F;

    /// <summary>The green weight of luminance the Filter Effects specification uses.</summary>
    private const float LumaGreen = 0.715F;

    /// <summary>The blue weight of luminance the Filter Effects specification uses.</summary>
    private const float LumaBlue = 0.072F;

    /// <summary>The red weight of luminance the specification uses for grayscale, from Rec. 709.</summary>
    private const float GrayRed = 0.2126F;

    /// <summary>The green weight of luminance the specification uses for grayscale, from Rec. 709.</summary>
    private const float GrayGreen = 0.7152F;

    /// <summary>The blue weight of luminance the specification uses for grayscale, from Rec. 709.</summary>
    private const float GrayBlue = 0.0722F;

    /// <summary>The weight of the red input in the green output's sine term of a hue rotation.</summary>
    private const float HueSineGreenFromRed = 0.143F;

    /// <summary>The weight of the green input in the green output's sine term of a hue rotation.</summary>
    private const float HueSineGreenFromGreen = 0.140F;

    /// <summary>The weight of the blue input in the green output's sine term of a hue rotation.</summary>
    private const float HueSineGreenFromBlue = -0.283F;

    /// <summary>The sepia red output's weight of red.</summary>
    private const float SepiaRedFromRed = 0.393F;

    /// <summary>The sepia red output's weight of green.</summary>
    private const float SepiaRedFromGreen = 0.769F;

    /// <summary>The sepia red output's weight of blue.</summary>
    private const float SepiaRedFromBlue = 0.189F;

    /// <summary>The sepia green output's weight of red.</summary>
    private const float SepiaGreenFromRed = 0.349F;

    /// <summary>The sepia green output's weight of green.</summary>
    private const float SepiaGreenFromGreen = 0.686F;

    /// <summary>The sepia green output's weight of blue.</summary>
    private const float SepiaGreenFromBlue = 0.168F;

    /// <summary>The sepia blue output's weight of red.</summary>
    private const float SepiaBlueFromRed = 0.272F;

    /// <summary>The sepia blue output's weight of green.</summary>
    private const float SepiaBlueFromGreen = 0.534F;

    /// <summary>The sepia blue output's weight of blue.</summary>
    private const float SepiaBlueFromBlue = 0.131F;

    /// <summary>The middle of the intensity range, which contrast pivots around.</summary>
    private const float MiddleGrey = 0.5F;

    /// <summary>The degrees in a half turn.</summary>
    private const float HalfTurnDegrees = 180F;

    /// <summary>Scales every colour channel.</summary>
    /// <param name="amount">The factor: 0 is black, 1 changes nothing, above 1 brightens.</param>
    /// <returns>The adjustment.</returns>
    public static ImageColorMatrix Brightness(float amount)
    {
        var factor = Factor(amount);
        return new(new(factor, 0, 0, 0), new(0, factor, 0, 0), new(0, 0, factor, 0), 1);
    }

    /// <summary>Spreads or squeezes each channel around middle grey.</summary>
    /// <param name="amount">The factor: 0 is flat grey, 1 changes nothing, above 1 adds contrast.</param>
    /// <returns>The adjustment.</returns>
    public static ImageColorMatrix Contrast(float amount)
    {
        var factor = Factor(amount);
        var offset = MiddleGrey - (MiddleGrey * factor);
        return new(new(factor, 0, 0, offset), new(0, factor, 0, offset), new(0, 0, factor, offset), 1);
    }

    /// <summary>Moves each colour towards or away from its luminance.</summary>
    /// <param name="amount">The factor: 0 is grey, 1 changes nothing, above 1 strengthens colour.</param>
    /// <returns>The adjustment.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageColorMatrix Saturation(float amount) => Desaturate(Factor(amount), new(LumaRed, LumaGreen, LumaBlue, 0));

    /// <summary>Replaces colour with its luminance, using the Rec. 709 weights the specification gives for grayscale.</summary>
    /// <param name="amount">How far to go, from 0 (no change) to 1 (fully grey).</param>
    /// <returns>The adjustment.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageColorMatrix Grayscale(float amount) => Desaturate(1 - Fraction(amount), new(GrayRed, GrayGreen, GrayBlue, 0));

    /// <summary>Tints colour towards brown, like an old photograph.</summary>
    /// <param name="amount">How far to go, from 0 (no change) to 1 (full sepia).</param>
    /// <returns>The adjustment.</returns>
    public static ImageColorMatrix Sepia(float amount)
    {
        var full = Fraction(amount);
        var keep = 1 - full;
        return new(
            new(SepiaRedFromRed + ((1 - SepiaRedFromRed) * keep), SepiaRedFromGreen * full, SepiaRedFromBlue * full, 0),
            new(SepiaGreenFromRed * full, SepiaGreenFromGreen + ((1 - SepiaGreenFromGreen) * keep), SepiaGreenFromBlue * full, 0),
            new(SepiaBlueFromRed * full, SepiaBlueFromGreen * full, SepiaBlueFromBlue + ((1 - SepiaBlueFromBlue) * keep), 0),
            1);
    }

    /// <summary>Turns each colour channel towards its opposite.</summary>
    /// <param name="amount">How far to go, from 0 (no change) to 1 (fully inverted).</param>
    /// <returns>The adjustment.</returns>
    public static ImageColorMatrix Invert(float amount)
    {
        var full = Fraction(amount);
        var slope = 1 - full - full;
        return new(new(slope, 0, 0, full), new(0, slope, 0, full), new(0, 0, slope, full), 1);
    }

    /// <summary>Rotates every hue around the colour wheel while keeping luminance close.</summary>
    /// <param name="degrees">The rotation in degrees.</param>
    /// <returns>The adjustment.</returns>
    public static ImageColorMatrix HueRotate(float degrees)
    {
        var (sine, cosine) = MathF.SinCos(degrees * MathF.PI / HalfTurnDegrees);
        return new(
            HueRow(cosine, sine, new(1, 0, 0, 0), new(-LumaRed, -LumaGreen, 1 - LumaBlue, 0)),
            HueRow(cosine, sine, new(0, 1, 0, 0), new(HueSineGreenFromRed, HueSineGreenFromGreen, HueSineGreenFromBlue, 0)),
            HueRow(cosine, sine, new(0, 0, 1, 0), new(LumaRed - 1, LumaGreen, LumaBlue, 0)),
            1);
    }

    /// <summary>Scales alpha, making the image more transparent.</summary>
    /// <param name="amount">The factor, from 0 (invisible) to 1 (no change).</param>
    /// <returns>The adjustment.</returns>
    public static ImageColorMatrix Opacity(float amount) => ImageColorMatrix.Identity with { Alpha = Fraction(amount) };

    /// <summary>Builds a matrix that moves each colour towards its luminance: each row is the luminance weights plus the amount of the part that is not luminance.</summary>
    /// <param name="amount">The checked factor: 0 is grey, 1 changes nothing.</param>
    /// <param name="luma">The luminance weights, in the red, green and blue fields.</param>
    /// <returns>The adjustment.</returns>
    private static ImageColorMatrix Desaturate(float amount, ImageColorRow luma)
    {
        var keep = 1 - amount;
        return new(
            new(luma.Red + amount - (luma.Red * amount), luma.Green * keep, luma.Blue * keep, 0),
            new(luma.Red * keep, luma.Green + amount - (luma.Green * amount), luma.Blue * keep, 0),
            new(luma.Red * keep, luma.Green * keep, luma.Blue + amount - (luma.Blue * amount), 0),
            1);
    }

    /// <summary>Builds one row of a hue rotation: luminance, plus the cosine of the part that is not luminance, plus the sine terms.</summary>
    /// <param name="cosine">The cosine of the angle.</param>
    /// <param name="sine">The sine of the angle.</param>
    /// <param name="unit">The row that keeps this channel unchanged.</param>
    /// <param name="sineTerms">The weights the sine multiplies.</param>
    /// <returns>The row.</returns>
    private static ImageColorRow HueRow(float cosine, float sine, ImageColorRow unit, ImageColorRow sineTerms) =>
        new(
            LumaRed + (cosine * (unit.Red - LumaRed)) + (sine * sineTerms.Red),
            LumaGreen + (cosine * (unit.Green - LumaGreen)) + (sine * sineTerms.Green),
            LumaBlue + (cosine * (unit.Blue - LumaBlue)) + (sine * sineTerms.Blue),
            0);

    /// <summary>Checks a factor is a finite number that is not negative.</summary>
    /// <param name="amount">The factor to check.</param>
    /// <returns>The checked factor.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The factor is negative, infinite or not a number.</exception>
    private static float Factor(float amount)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(float.IsFinite(amount), true, nameof(amount));
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        return amount;
    }

    /// <summary>Checks an amount is a number and limits it to the range 0 to 1, as the specification does.</summary>
    /// <param name="amount">The amount.</param>
    /// <returns>The limited amount.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not a number.</exception>
    private static float Fraction(float amount)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(float.IsNaN(amount), false, nameof(amount));
        return Math.Clamp(amount, 0, 1);
    }
}
