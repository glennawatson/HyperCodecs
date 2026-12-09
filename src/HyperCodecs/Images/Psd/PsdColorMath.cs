// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>Converts nominal Photoshop colour samples without applying an embedded profile.</summary>
internal static class PsdColorMath
{
    /// <summary>The maximum packed sample.</summary>
    private const float SampleMaximum = byte.MaxValue;

    /// <summary>The offset for rounding a nonnegative float to the nearest byte.</summary>
    private const float RoundHalfUp = 0.5F;

    /// <summary>The encoded byte corresponding to zero Lab chroma.</summary>
    private const float ByteChromaMidpoint = 128;

    /// <summary>The normalized word sample corresponding to zero Lab chroma.</summary>
    private const float WordChromaNeutral = 32768F / ushort.MaxValue;

    /// <summary>The CIELAB luminance limit.</summary>
    private const float LabLumaMaximum = 100;

    /// <summary>The luminance transform offset.</summary>
    private const float LabOffset = 16;

    /// <summary>The luminance transform scale.</summary>
    private const float LabScale = 116;

    /// <summary>The a* divisor in the inverse Lab transform.</summary>
    private const float LabChromaAScale = 500;

    /// <summary>The b* divisor in the inverse Lab transform.</summary>
    private const float LabChromaBScale = 200;

    /// <summary>The transition between the linear and cubic CIELAB branches.</summary>
    private const float LabDelta = 6F / 29F;

    /// <summary>The offset of the linear CIELAB branch.</summary>
    private const float LabLinearOffset = 4F / 29F;

    /// <summary>The slope of the linear CIELAB branch.</summary>
    private const float LabLinearScale = 3F * LabDelta * LabDelta;

    /// <summary>The CIE D50 white-point X coordinate.</summary>
    private const float WhiteX = 0.96422F;

    /// <summary>The CIE D50 white-point Z coordinate.</summary>
    private const float WhiteZ = 0.82521F;

    /// <summary>The sRGB transfer function cutover.</summary>
    private const float SrgbCutover = 0.0031308F;

    /// <summary>The linear sRGB transfer scale.</summary>
    private const float SrgbLinearScale = 12.92F;

    /// <summary>The power branch sRGB transfer scale.</summary>
    private const float SrgbPowerScale = 1.055F;

    /// <summary>The power branch offset.</summary>
    private const float SrgbPowerOffset = 0.055F;

    /// <summary>The sRGB encoding exponent.</summary>
    private const float SrgbPower = 1F / 2.4F;

    /// <summary>The sRGB red contribution from D50 X.</summary>
    private const float RedX = 3.1338561F;

    /// <summary>The sRGB red contribution from D50 Y.</summary>
    private const float RedY = -1.6168667F;

    /// <summary>The sRGB red contribution from D50 Z.</summary>
    private const float RedZ = -0.4906146F;

    /// <summary>The sRGB green contribution from D50 X.</summary>
    private const float GreenX = -0.9787684F;

    /// <summary>The sRGB green contribution from D50 Y.</summary>
    private const float GreenY = 1.9161415F;

    /// <summary>The sRGB green contribution from D50 Z.</summary>
    private const float GreenZ = 0.0334540F;

    /// <summary>The sRGB blue contribution from D50 X.</summary>
    private const float BlueX = 0.0719453F;

    /// <summary>The sRGB blue contribution from D50 Y.</summary>
    private const float BlueY = -0.2289914F;

    /// <summary>The sRGB blue contribution from D50 Z.</summary>
    private const float BlueZ = 1.4052427F;

    /// <summary>Clamps and rounds a normalized sample, treating NaN as zero.</summary>
    /// <param name="value">A linear or encoded sample, depending on the caller.</param>
    /// <returns>The eight-bit sample.</returns>
    internal static byte Quantize(float value) => value > 0
        ? (byte)((MathF.Min(value, 1) * SampleMaximum) + RoundHalfUp)
        : (byte)0;

    /// <summary>Unblends a partially transparent sample from its matte.</summary>
    /// <param name="value">The blended sample.</param>
    /// <param name="alpha">The normalized alpha sample.</param>
    /// <param name="matte">The sample value representing the white matte.</param>
    /// <returns>The straight-colour sample.</returns>
    internal static float Unmatte(float value, float alpha, float matte) => alpha is > 0 and < 1
        ? (value - (matte * (1 - alpha))) / alpha
        : value;

    /// <summary>Returns the normalized sample representing neutral chroma.</summary>
    /// <param name="depth">The Lab sample depth.</param>
    /// <returns>The neutral sample.</returns>
    internal static float LabNeutral(int depth) => depth == PsdHeader.ByteDepth ? ByteChromaMidpoint / SampleMaximum : WordChromaNeutral;

    /// <summary>Converts D50 Lab to nominal sRGB.</summary>
    /// <param name="lightness">The normalized lightness.</param>
    /// <param name="redGreen">The normalized red-green component.</param>
    /// <param name="yellowBlue">The normalized yellow-blue component.</param>
    /// <param name="depth">The Lab sample depth.</param>
    /// <param name="alpha">The normalized alpha sample.</param>
    /// <param name="destination">The four output pixel bytes.</param>
    internal static void WriteLab(float lightness, float redGreen, float yellowBlue, int depth, float alpha, Span<byte> destination)
    {
        var neutral = LabNeutral(depth);
        var compressedY = ((lightness * LabLumaMaximum) + LabOffset) / LabScale;
        var compressedX = compressedY + (((redGreen - neutral) * SampleMaximum) / LabChromaAScale);
        var compressedZ = compressedY - (((yellowBlue - neutral) * SampleMaximum) / LabChromaBScale);
        var x = WhiteX * ToXyz(compressedX);
        var y = ToXyz(compressedY);
        var z = WhiteZ * ToXyz(compressedZ);
        var red = ToSrgb((RedX * x) + (RedY * y) + (RedZ * z));
        var green = ToSrgb((GreenX * x) + (GreenY * y) + (GreenZ * z));
        var blue = ToSrgb((BlueX * x) + (BlueY * y) + (BlueZ * z));
        PsdPixels.Write(destination, Quantize(red), Quantize(green), Quantize(blue), Quantize(alpha));
    }

    /// <summary>Reverses the CIELAB transfer function.</summary>
    /// <param name="value">The encoded axis.</param>
    /// <returns>The relative XYZ coordinate.</returns>
    private static float ToXyz(float value) => value > LabDelta
        ? value * value * value
        : LabLinearScale * (value - LabLinearOffset);

    /// <summary>Applies the nominal sRGB transfer function.</summary>
    /// <param name="value">The linear colour sample.</param>
    /// <returns>The encoded colour sample.</returns>
    private static float ToSrgb(float value) => value <= SrgbCutover
        ? SrgbLinearScale * value
        : (SrgbPowerScale * MathF.Pow(value, SrgbPower)) - SrgbPowerOffset;
}
