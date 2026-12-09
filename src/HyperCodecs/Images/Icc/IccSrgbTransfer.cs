// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Clips and quantizes linear red-green-blue using the IEC sRGB transfer curve (T.800 J.9.3 equation J-8).</summary>
internal static class IccSrgbTransfer
{
    /// <summary>The inverse transfer breakpoint in encoded sRGB.</summary>
    private const double EncodedBreakpoint = 0.04045;

    /// <summary>The slope of the linear part of the sRGB transfer curve.</summary>
    private const double LinearScale = 12.92;

    /// <summary>The numerator offset in the inverse power curve.</summary>
    private const double PowerOffset = 0.055;

    /// <summary>The numerator scale in the inverse power curve.</summary>
    private const double PowerScale = 1.055;

    /// <summary>The exponent of the inverse power curve.</summary>
    private const double InverseGamma = 2.4;

    /// <summary>The offset from an integer code to its next rounding boundary.</summary>
    private const double HalfCode = 0.5;

    /// <summary>The linear search grid. Each cell is smaller than the closest two rounding boundaries, 1/(255 × 12.92).</summary>
    private const int Bins = 4096;

    /// <summary>The exact linear thresholds between two successive byte codes.</summary>
    private static readonly double[] Boundaries = BuildBoundaries();

    /// <summary>The encoded sample below the only possible boundary within each bin.</summary>
    private static readonly byte[] Codes = BuildCodes(Boundaries);

    /// <summary>Encodes a linear channel without evaluating a power function per pixel.</summary>
    /// <param name="linear">The channel in linear sRGB.</param>
    /// <returns>The nearest sRGB byte, clipping outside the destination gamut.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Encode(double linear)
    {
        if (linear <= 0)
        {
            return 0;
        }

        if (linear >= 1)
        {
            return byte.MaxValue;
        }

        var code = Codes[(int)(linear * Bins)];
        if (code == byte.MaxValue)
        {
            return code;
        }

        var boundary = Boundaries[code];
        return linear > boundary || ((code & 1) != 0 && linear >= boundary) ? (byte)(code + 1) : code;
    }

    /// <summary>Converts normalized sRGB to linear light.</summary>
    /// <param name="encoded">A channel in the range from zero to one.</param>
    /// <returns>The linear channel.</returns>
    internal static double Decode(double encoded) => encoded <= EncodedBreakpoint
        ? encoded / LinearScale
        : Math.Pow((encoded + PowerOffset) / PowerScale, InverseGamma);

    /// <summary>Converts all sRGB quantization midpoints to linear light once.</summary>
    /// <returns>The increasing rounding thresholds.</returns>
    private static double[] BuildBoundaries()
    {
        var thresholds = new double[byte.MaxValue];
        for (var code = 0; code < thresholds.Length; code++)
        {
            var encoded = (code + HalfCode) / byte.MaxValue;
            thresholds[code] = Decode(encoded);
        }

        return thresholds;
    }

    /// <summary>Builds an index by locating each cell's lower edge among the sRGB rounding thresholds.</summary>
    /// <param name="thresholds">The increasing linear thresholds between byte codes.</param>
    /// <returns>The first possible code per linear bin.</returns>
    private static byte[] BuildCodes(ReadOnlySpan<double> thresholds)
    {
        var codes = new byte[Bins];
        var code = 0;
        for (var bin = 0; bin < codes.Length; bin++)
        {
            var edge = bin * (1.0 / Bins);
            while (code < thresholds.Length && thresholds[code] < edge)
            {
                code++;
            }

            codes[bin] = (byte)code;
        }

        return codes;
    }
}
