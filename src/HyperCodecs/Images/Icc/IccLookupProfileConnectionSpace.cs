// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Decodes the legacy tabular profile connection space values of ICC.1:2022 sections 10.10 and 10.11.</summary>
internal static class IccLookupProfileConnectionSpace
{
    /// <summary>The ICC XYZ colour space signature.</summary>
    internal const uint Xyz = 0x58595A20;

    /// <summary>The ICC Lab colour space signature.</summary>
    internal const uint Lab = 0x4C616220;

    /// <summary>The X coordinate of the profile connection space illuminant, ICC.1 section 7.2.16.</summary>
    internal const double WhiteX = 0.9642;

    /// <summary>The Z coordinate of the profile connection space illuminant.</summary>
    internal const double WhiteZ = 0.8249;

    /// <summary>One at 128 in the historical eight-bit XYZ interpretation.</summary>
    private const double Xyz8Scale = byte.MaxValue / 128.0;

    /// <summary>One at 32768 in the 16-bit PCSXYZ encoding.</summary>
    private const double Xyz16Scale = ushort.MaxValue / 32_768.0;

    /// <summary>The upper valid code for legacy 16-bit L*.</summary>
    private const double LegacyLabWhite = 65_280.0;

    /// <summary>The lightness of reference white in Lab units.</summary>
    private const double LightnessRange = 100;

    /// <summary>The biased chromatic value for neutral in Lab tables.</summary>
    private const double ChromaMidpoint = 128;

    /// <summary>The offset in the CIELab lightness definition.</summary>
    private const double LightnessOffset = 16;

    /// <summary>The multiplier from relative Y to L*.</summary>
    private const double LightnessScale = 116;

    /// <summary>The scale of the red-green coordinate.</summary>
    private const double RedGreenScale = 500;

    /// <summary>The scale of the yellow-blue coordinate.</summary>
    private const double YellowBlueScale = 200;

    /// <summary>The boundary between the linear and cubic inverse Lab functions.</summary>
    private const double LabThreshold = 6.0 / 29.0;

    /// <summary>The slope of the linear inverse Lab function.</summary>
    private const double LabSlope = 3 * LabThreshold * LabThreshold;

    /// <summary>The offset of the linear inverse Lab function.</summary>
    private const double LabOffset = 4.0 / 29.0;

    /// <summary>Converts the normalized tabular outputs to D50 PCSXYZ.</summary>
    /// <param name="value">The three unit-range lookup outputs.</param>
    /// <param name="lab">Whether the encoded space is Lab rather than XYZ.</param>
    /// <param name="wide">Whether the legacy tag carries 16-bit codes.</param>
    /// <returns>The decoded tristimulus values.</returns>
    internal static IccXyz Decode(Vector128<float> value, bool lab, bool wide)
    {
        const int Blue = 2;
        var first = value.GetElement(0);
        var second = value.GetElement(1);
        var third = value.GetElement(Blue);
        if (!lab)
        {
            // ICC.1 leaves lut8Type with PCSXYZ implementation-defined. Use the legacy 1.7 fixed-point convention.
            var scale = wide ? Xyz16Scale : Xyz8Scale;
            return new(first * scale, second * scale, third * scale);
        }

        const double ChromaWideScale = ushort.MaxValue / 256.0;
        var lightness = wide ? Math.Min(LightnessRange, first * (LightnessRange * ushort.MaxValue / LegacyLabWhite)) : first * LightnessRange;
        var chromaScale = wide ? ChromaWideScale : byte.MaxValue;
        return FromLab(lightness, (second * chromaScale) - ChromaMidpoint, (third * chromaScale) - ChromaMidpoint);
    }

    /// <summary>Decodes the full-range Lab or 16-bit-normalized XYZ range of lutAToBType.</summary>
    /// <param name="value">The three normalized output values.</param>
    /// <param name="lab">Whether the profile connection space is full-range Lab.</param>
    /// <returns>The decoded D50 tristimulus values.</returns>
    internal static IccXyz DecodeAToB(Vector128<float> value, bool lab)
    {
        const int Blue = 2;
        var first = value.GetElement(0);
        var second = value.GetElement(1);
        var third = value.GetElement(Blue);
        return lab
            ? FromLab(first * LightnessRange, ((double)second * byte.MaxValue) - ChromaMidpoint, ((double)third * byte.MaxValue) - ChromaMidpoint)
            : new(first * Xyz16Scale, second * Xyz16Scale, third * Xyz16Scale);
    }

    /// <summary>Encodes D50 XYZ for a legacy or multi-stage profile connection space-to-device lookup.</summary>
    /// <param name="xyz">The D50 connection-space colour.</param>
    /// <param name="lab">Whether the lookup uses Lab.</param>
    /// <param name="byteXyz">Whether the XYZ input uses the historical 8-bit encoding.</param>
    /// <param name="legacyLab">Whether the lookup expects the legacy 16-bit Lab range.</param>
    /// <returns>The three normalized profile connection space codes.</returns>
    internal static Vector128<float> Encode(IccXyz xyz, bool lab, bool byteXyz, bool legacyLab)
    {
        if (!lab)
        {
            var unit = byteXyz ? 1 / Xyz8Scale : 1 / Xyz16Scale;
            return Vector128.Create((float)(xyz.X * unit), (float)(xyz.Y * unit), (float)(xyz.Z * unit), 0);
        }

        // ICC.1 Annex A defines Lab from D50 XYZ; Annex D gives the full-range profile connection space encoding.
        var compressedY = Compress(xyz.Y);
        var lightness = ((LightnessScale * compressedY) - LightnessOffset) / LightnessRange;
        var redGreen = ((RedGreenScale * (Compress(xyz.X / WhiteX) - compressedY)) + ChromaMidpoint) / byte.MaxValue;
        var yellowBlue = ((YellowBlueScale * (compressedY - Compress(xyz.Z / WhiteZ))) + ChromaMidpoint) / byte.MaxValue;
        var scale = legacyLab ? LegacyLabWhite / ushort.MaxValue : 1;
        return Vector128.Create(
            (float)(Math.Clamp(lightness, 0, 1) * scale),
            (float)(Math.Clamp(redGreen, 0, 1) * scale),
            (float)(Math.Clamp(yellowBlue, 0, 1) * scale),
            0);
    }

    /// <summary>Converts CIELab in physical units to the ICC D50 tristimulus values.</summary>
    /// <param name="lightness">The L* value.</param>
    /// <param name="redGreen">The a* value.</param>
    /// <param name="yellowBlue">The b* value.</param>
    /// <returns>The corresponding PCSXYZ value.</returns>
    internal static IccXyz FromLab(double lightness, double redGreen, double yellowBlue)
    {
        var relative = FromLabRelative(lightness, redGreen, yellowBlue);
        return new(WhiteX * relative.X, relative.Y, WhiteZ * relative.Z);
    }

    /// <summary>Converts CIELab to XYZ relative to the three coordinates of the reference white.</summary>
    /// <param name="lightness">The L* value.</param>
    /// <param name="redGreen">The a* value.</param>
    /// <param name="yellowBlue">The b* value.</param>
    /// <returns>The three white-relative tristimulus values.</returns>
    internal static IccXyz FromLabRelative(double lightness, double redGreen, double yellowBlue)
    {
        var scaledLightness = (lightness + LightnessOffset) / LightnessScale;
        return new(Expand(scaledLightness + (redGreen / RedGreenScale)), Expand(scaledLightness), Expand(scaledLightness - (yellowBlue / YellowBlueScale)));
    }

    /// <summary>Converts four Lab colours to XYZ relative to their reference white.</summary>
    /// <param name="lightness">Four L* values.</param>
    /// <param name="redGreen">Four a* values.</param>
    /// <param name="yellowBlue">Four b* values.</param>
    /// <param name="x">The corresponding relative X values.</param>
    /// <param name="y">The corresponding relative Y values.</param>
    /// <param name="z">The corresponding relative Z values.</param>
    internal static void FromLabRelative(
        Vector256<double> lightness,
        Vector256<double> redGreen,
        Vector256<double> yellowBlue,
        out Vector256<double> x,
        out Vector256<double> y,
        out Vector256<double> z)
    {
        var scaledLightness = (lightness + Vector256.Create(LightnessOffset)) * (1.0 / LightnessScale);
        x = Expand(scaledLightness + (redGreen * (1.0 / RedGreenScale)));
        y = Expand(scaledLightness);
        z = Expand(scaledLightness - (yellowBlue * (1.0 / YellowBlueScale)));
    }

    /// <summary>Inverts the CIELab lightness function on a normalized tristimulus.</summary>
    /// <param name="value">A CIELab intermediate.</param>
    /// <returns>The corresponding normalized tristimulus.</returns>
    private static double Expand(double value) => value > LabThreshold ? value * value * value : LabSlope * (value - LabOffset);

    /// <summary>Evaluates the same inverse Lab function in each vector lane.</summary>
    /// <param name="value">The Lab intermediate values.</param>
    /// <returns>The corresponding normalized tristimulus values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<double> Expand(Vector256<double> value) => Vector256.ConditionalSelect(
        Vector256.GreaterThan(value, Vector256.Create(LabThreshold)),
        value * value * value,
        (value - Vector256.Create(LabOffset)) * LabSlope);

    /// <summary>Converts a white-normalized component into the piecewise Lab coordinate.</summary>
    /// <param name="value">The white-normalized tristimulus.</param>
    /// <returns>The Lab intermediate.</returns>
    private static double Compress(double value)
    {
        const double Root = 6.0 / 29.0;
        const double Threshold = Root * Root * Root;
        const double Slope = 1 / (3 * Root * Root);
        const double Offset = 4.0 / 29.0;
        return value > Threshold ? Math.Cbrt(value) : (Slope * value) + Offset;
    }
}
