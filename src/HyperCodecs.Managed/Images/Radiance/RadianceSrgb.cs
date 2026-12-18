// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Radiance;

/// <summary>Stores the inverse sRGB transfer curve for the byte pixel adapter.</summary>
internal static class RadianceSrgb
{
    /// <summary>The transition from the linear to the power part of the transfer curve.</summary>
    private const double EncodedBreakpoint = 0.04045;

    /// <summary>The slope of the linear part of the sRGB transfer curve.</summary>
    private const double LinearScale = 12.92;

    /// <summary>The numerator offset in the inverse power curve.</summary>
    private const double PowerOffset = 0.055;

    /// <summary>The numerator scale in the inverse power curve.</summary>
    private const double PowerScale = 1.055;

    /// <summary>The exponent of the inverse power curve.</summary>
    private const double InverseGamma = 2.4;

    /// <summary>The linear light value of every encoded sRGB byte.</summary>
    private static readonly float[] Table = BuildSamples();

    /// <summary>Gets the linear light value of every encoded sRGB byte.</summary>
    internal static ReadOnlySpan<float> Samples => Table;

    /// <summary>Computes one inverse transfer value for every possible byte.</summary>
    /// <returns>The linear-light lookup table.</returns>
    private static float[] BuildSamples()
    {
        var table = new float[byte.MaxValue + 1];
        for (var code = 0; code < table.Length; code++)
        {
            var value = code / (double)byte.MaxValue;
            table[code] = (float)(value <= EncodedBreakpoint
                ? value / LinearScale
                : Math.Pow((value + PowerOffset) / PowerScale, InverseGamma));
        }

        return table;
    }
}
