// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts TIFF 6.0 section 23 CIELAB samples to sRGB with a D65 reference white.</summary>
internal static class TiffLabColor
{
    /// <summary>The number of components in a CIELAB color sample.</summary>
    internal const int ColorSamples = 3;

    /// <summary>The maximum CIELAB lightness.</summary>
    private const double MaximumLightness = 100;

    /// <summary>The lightness offset in the CIE transform.</summary>
    private const double LightnessOffset = 16;

    /// <summary>The lightness multiplier in the CIE transform.</summary>
    private const double LightnessScale = 116;

    /// <summary>The multiplier for the red/green axis.</summary>
    private const double RedGreenScale = 500;

    /// <summary>The multiplier for the yellow/blue axis.</summary>
    private const double YellowBlueScale = 200;

    /// <summary>The boundary between the linear and cube-root parts of the CIE transform.</summary>
    private const double LabThreshold = 6.0 / 29.0;

    /// <summary>The slope of the linear part of the inverse CIE transform.</summary>
    private const double LabLinearSlope = 3 * LabThreshold * LabThreshold;

    /// <summary>The X value of D65 reference white, relative to Y.</summary>
    private const double WhiteX = 0.95047;

    /// <summary>The Z value of D65 reference white, relative to Y.</summary>
    private const double WhiteZ = 1.08883;

    /// <summary>The boundary of the linear part of the sRGB transfer function.</summary>
    private const double SrgbThreshold = 0.0031308;

    /// <summary>The linear slope of the sRGB transfer function.</summary>
    private const double SrgbSlope = 12.92;

    /// <summary>The exponent denominator of the nonlinear sRGB transfer function.</summary>
    private const double SrgbGamma = 2.4;

    /// <summary>The scale of the nonlinear sRGB transfer function.</summary>
    private const double SrgbScale = 1.055;

    /// <summary>The offset of the nonlinear sRGB transfer function.</summary>
    private const double SrgbOffset = 0.055;

    /// <summary>Converts one L* sample, with optional signed a* and b*, into straight-alpha RGBA8.</summary>
    /// <param name="samples">The stored pixel samples.</param>
    /// <param name="output">The four destination bytes.</param>
    /// <param name="colorSamples">The color sample count, either 1 or 3.</param>
    /// <param name="alpha">The stored alpha or full opacity.</param>
    /// <param name="associated">Whether the color samples are associated with alpha.</param>
    internal static void WritePixel(ReadOnlySpan<byte> samples, Span<byte> output, int colorSamples, byte alpha, bool associated)
    {
        const double XToRed = 3.2404542;
        const double YToRed = -1.5371385;
        const double ZToRed = -0.4985314;
        const double XToGreen = -0.9692660;
        const double YToGreen = 1.8760108;
        const double ZToGreen = 0.0415560;
        const double XToBlue = 0.0556434;
        const double YToBlue = -0.2040259;
        const double ZToBlue = 1.0572252;
        const int YellowBlueSample = 2;

        var scale = associated ? AlphaScale(alpha) : 1;
        var lightness = Math.Min(MaximumLightness, samples[0] * scale * (MaximumLightness / byte.MaxValue));
        var redGreen = colorSamples == 1 ? 0 : (sbyte)samples[1] * scale;
        var yellowBlue = colorSamples == 1 ? 0 : (sbyte)samples[YellowBlueSample] * scale;
        var relativeY = (lightness + LightnessOffset) / LightnessScale;
        var x = WhiteX * Expand(relativeY + (redGreen / RedGreenScale));
        var y = Expand(relativeY);
        var z = WhiteZ * Expand(relativeY - (yellowBlue / YellowBlueScale));

        output[0] = Encode((x * XToRed) + (y * YToRed) + (z * ZToRed));
        output[1] = Encode((x * XToGreen) + (y * YToGreen) + (z * ZToGreen));
        output[YellowBlueSample] = Encode((x * XToBlue) + (y * YToBlue) + (z * ZToBlue));
        output[^1] = alpha;
    }

    /// <summary>Returns the multiplier that removes associated alpha.</summary>
    /// <param name="alpha">The alpha sample.</param>
    /// <returns>The inverse opacity, or zero for a fully transparent pixel.</returns>
    private static double AlphaScale(byte alpha) => alpha == 0 ? 0 : (double)byte.MaxValue / alpha;

    /// <summary>Converts a CIE nonlinear component to normalized tristimulus.</summary>
    /// <param name="component">A CIE nonlinear component.</param>
    /// <returns>The corresponding normalized tristimulus.</returns>
    private static double Expand(double component) => component > LabThreshold
        ? component * component * component
        : LabLinearSlope * (component - (LightnessOffset / LightnessScale));

    /// <summary>Quantizes a linear component after clipping it to the sRGB gamut.</summary>
    /// <param name="component">A linear red-green-blue component.</param>
    /// <returns>The sRGB sample.</returns>
    private static byte Encode(double component)
    {
        var linear = Math.Clamp(component, 0, 1);
        var srgb = linear <= SrgbThreshold
            ? SrgbSlope * linear
            : (SrgbScale * Math.Pow(linear, 1 / SrgbGamma)) - SrgbOffset;
        return (byte)Math.Round(srgb * byte.MaxValue);
    }
}
