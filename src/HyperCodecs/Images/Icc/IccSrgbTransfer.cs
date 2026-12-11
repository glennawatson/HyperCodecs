// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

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

    /// <summary>
    /// For each bin, the smallest float that rounds its code up to the next one; infinity for the last code. Ties round to even,
    /// so an odd code steps up on its boundary and an even code only above it. Indexing by bin, like <see cref="Codes"/>, lets
    /// both loads run at once instead of one waiting for the other.
    /// </summary>
    private static readonly float[] RoundUp = BuildRoundUp(Boundaries, Codes);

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

    /// <summary>
    /// Encodes a float linear channel exactly as <see cref="Encode(double)"/> encodes it widened to double, with one comparison and
    /// no branch that depends on the value. Colourful images make the branching encoder guess wrong on most pixels.
    /// </summary>
    /// <param name="linear">The channel in linear sRGB.</param>
    /// <returns>The nearest sRGB byte, clipping outside the destination gamut.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte Encode(float linear)
    {
        // One converts to the bin past the end, so the index is capped; NaN passes the clamp, converts to bin zero and fails
        // the comparison.
        var clipped = Math.Clamp(linear, 0, 1);
        return EncodeBin(clipped, Math.Min((int)(clipped * Bins), Bins - 1));
    }

    /// <summary>
    /// Encodes the first three lanes of linear sRGB exactly as <see cref="Encode(double)"/> encodes each one. The lanes are
    /// clipped together with vector minimum and maximum, because colourful device data often leaves the sRGB gamut and a
    /// branching clip would then guess wrong.
    /// </summary>
    /// <param name="linear">Linear red, green and blue in the first three lanes.</param>
    /// <returns>Blue in the low byte, then green, then red.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint EncodeBlueGreenRed(Vector128<float> linear)
    {
        const int Blue = 2;
        const int GreenShift = 8;
        const int RedShift = 16;

        // A NaN lane either clips to zero or stays NaN and converts to bin zero, depending on the CPU; both fail the comparison,
        // so NaN encodes as zero as in the double encoder. One converts to the bin past the end, so bins are capped.
        var clipped = Vector128.MinNative(Vector128.MaxNative(linear, Vector128<float>.Zero), Vector128<float>.One);
        var bins = Vector128.Min(Vector128.ConvertToInt32Native(clipped * Bins), Vector128.Create(Bins - 1));
        return EncodeBin(clipped.GetElement(Blue), bins.GetElement(Blue))
            | ((uint)EncodeBin(clipped.GetElement(1), bins.GetElement(1)) << GreenShift)
            | ((uint)EncodeBin(clipped.GetElement(0), bins.GetElement(0)) << RedShift);
    }

    /// <summary>Converts normalized sRGB to linear light.</summary>
    /// <param name="encoded">A channel in the range from zero to one.</param>
    /// <returns>The linear channel.</returns>
    internal static double Decode(double encoded) => encoded <= EncodedBreakpoint
        ? encoded / LinearScale
        : Math.Pow((encoded + PowerOffset) / PowerScale, InverseGamma);

    /// <summary>Encodes a linear channel already clipped to the gamut, with one comparison and no value-dependent branch.</summary>
    /// <param name="clipped">The channel from zero to one, or NaN, which encodes as zero.</param>
    /// <param name="bin">The channel's search bin.</param>
    /// <returns>The nearest sRGB byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte EncodeBin(float clipped, int bin) => (byte)(Codes[bin] + (clipped >= RoundUp[bin] ? 1 : 0));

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

    /// <summary>
    /// Converts each code's double boundary into the float a float input must reach to round up, so one float comparison gives
    /// the same answer as the double encoder's comparisons with the input widened to double.
    /// </summary>
    /// <param name="thresholds">The increasing linear thresholds between byte codes.</param>
    /// <param name="codes">The code below the only possible boundary within each bin.</param>
    /// <returns>One threshold per bin, with infinity where the code is the last, which never rounds up.</returns>
    private static float[] BuildRoundUp(ReadOnlySpan<double> thresholds, ReadOnlySpan<byte> codes)
    {
        var byCode = new float[byte.MaxValue + 1];
        for (var code = 0; code < thresholds.Length; code++)
        {
            var boundary = thresholds[code];
            var nearest = (float)boundary;
            var reaches = (code & 1) != 0 ? nearest >= boundary : nearest > boundary;
            byCode[code] = reaches ? nearest : MathF.BitIncrement(nearest);
        }

        byCode[byte.MaxValue] = float.PositiveInfinity;
        var byBin = new float[codes.Length];
        for (var bin = 0; bin < codes.Length; bin++)
        {
            byBin[bin] = byCode[codes[bin]];
        }

        return byBin;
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
