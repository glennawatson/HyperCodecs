// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Vorbis;

/// <summary>Evaluates the alternating line spectral pair products in Vorbis I §6.2.3.</summary>
internal static class VorbisLspResponse
{
    /// <summary>The specification's coefficient for converting decibels to linear gain.</summary>
    private const double DecibelsToNaturalLog = 0.11512925;

    /// <summary>Converts the doubled cosine back to a unit cosine.</summary>
    private const double Half = 0.5;

    /// <summary>The odd-order factor of the even-indexed polynomial.</summary>
    private const double Quarter = Half * Half;

    /// <summary>The number of coefficients in each alternating pair.</summary>
    private const int Pair = 2;

    /// <summary>Evaluates one gain per occupied Bark band using a reusable caller buffer.</summary>
    /// <param name="angles">The decoded angles, overwritten by their doubled cosines.</param>
    /// <param name="bands">The active block's Bark frequency runs.</param>
    /// <param name="peak">The decoded amplitude scaled to the floor's log amplitude range.</param>
    /// <param name="offset">The floor's amplitude offset in decibels.</param>
    /// <param name="gains">The destination for one linear gain per band.</param>
    /// <returns>Whether all gains are finite and representable.</returns>
    internal static bool Evaluate(Span<double> angles, ReadOnlySpan<VorbisLspBand> bands, double peak, int offset, Span<float> gains)
    {
        ConvertAngles(angles);
        var index = Vector256.IsHardwareAccelerated ? EvaluateVectors(angles, bands, peak, offset, gains) : 0;
        if (index < 0)
        {
            return false;
        }

        for (; index < bands.Length; index++)
        {
            var square = SquaredResponse(angles, bands[index].TwiceCosine);
            var gain = (float)Math.Exp(DecibelsToNaturalLog * ((peak / Math.Sqrt(square)) - offset));
            if (!float.IsFinite(gain))
            {
                return false;
            }

            gains[index] = gain;
        }

        return true;
    }

    /// <summary>Evaluates four independent frequencies at a time.</summary>
    /// <param name="coefficients">The doubled cosines of the LSP angles.</param>
    /// <param name="bands">The active block's Bark frequency runs.</param>
    /// <param name="peak">The scaled amplitude.</param>
    /// <param name="offset">The floor's amplitude offset in decibels.</param>
    /// <param name="gains">The destination for one linear gain per band.</param>
    /// <returns>The number of bands handled, or -1 for a nonfinite gain.</returns>
    private static int EvaluateVectors(ReadOnlySpan<double> coefficients, ReadOnlySpan<VorbisLspBand> bands, double peak, int offset, Span<float> gains)
    {
        const int LastLane = 3;
        var peakVector = Vector256.Create(peak);
        var offsetVector = Vector256.Create((double)offset);
        var conversion = Vector256.Create(DecibelsToNaturalLog);
        var maximum = Vector128.Create(float.MaxValue);
        var index = 0;
        for (; index <= bands.Length - Vector256<double>.Count; index += Vector256<double>.Count)
        {
            var frequencies = bands[index..];
            var cosine = Vector256.Create(frequencies[0].TwiceCosine, frequencies[1].TwiceCosine, frequencies[Pair].TwiceCosine, frequencies[LastLane].TwiceCosine);
            var denominator = Vector256.Sqrt(SquaredVectorResponse(coefficients, cosine));
            var exponential = Vector256.Exp(conversion * ((peakVector / denominator) - offsetVector));
            var narrowed = Vector256.Narrow(exponential, Vector256<double>.Zero).GetLower();
            if (!Vector128.LessThanOrEqualAll(narrowed, maximum))
            {
                return -1;
            }

            narrowed.CopyTo(gains[index..]);
        }

        return index;
    }

    /// <summary>Evaluates the squared spectral denominator for four doubled cosines.</summary>
    /// <param name="coefficients">The doubled cosines of the LSP angles.</param>
    /// <param name="twiceCosine">The doubled cosines of four Bark frequencies.</param>
    /// <returns>The squared spectral denominators before amplitude conversion.</returns>
    private static Vector256<double> SquaredVectorResponse(ReadOnlySpan<double> coefficients, Vector256<double> twiceCosine)
    {
        var pairs = coefficients.Length & ~1;
        var p = Vector256<double>.One;
        var q = Vector256<double>.One;
        for (var index = 0; index < pairs; index += Pair)
        {
            q *= Vector256.Create(coefficients[index]) - twiceCosine;
            p *= Vector256.Create(coefficients[index + 1]) - twiceCosine;
        }

        var cosine = Vector256.Create(Half) * twiceCosine;
        var lower = Vector256<double>.One - cosine;
        var upper = Vector256<double>.One + cosine;
        if (pairs != coefficients.Length)
        {
            q *= Vector256.Create(coefficients[^1]) - twiceCosine;
            return (p * p * lower * upper) + (q * q * Vector256.Create(Quarter));
        }

        return ((p * p * lower) + (q * q * upper)) * Vector256.Create(Half);
    }

    /// <summary>Calculates doubled cosines once, independent of the number of Bark bands.</summary>
    /// <param name="angles">The decoded angles to replace.</param>
    private static void ConvertAngles(Span<double> angles)
    {
        const double Two = 2;
        var index = 0;
        var width = Vector<double>.Count;
        if (Vector.IsHardwareAccelerated && angles.Length >= width)
        {
            for (; index <= angles.Length - width; index += width)
            {
                var cosine = Vector.Cos(new Vector<double>(angles[index..]));
                (cosine + cosine).CopyTo(angles[index..]);
            }
        }

        for (; index < angles.Length; index++)
        {
            angles[index] = Two * Math.Cos(angles[index]);
        }
    }

    /// <summary>Evaluates the sum of the two squared products at one frequency.</summary>
    /// <param name="coefficients">The doubled cosines of the LSP angles.</param>
    /// <param name="twiceCosine">The doubled cosine of the test frequency.</param>
    /// <returns>The squared spectral denominator before the amplitude conversion.</returns>
    private static double SquaredResponse(ReadOnlySpan<double> coefficients, double twiceCosine)
    {
        var oddOrder = (coefficients.Length & 1) != 0;
        var pairs = coefficients.Length & ~1;
        var p = 1D;
        var q = 1D;
        for (var index = 0; index < pairs; index += Pair)
        {
            q *= coefficients[index] - twiceCosine;
            p *= coefficients[index + 1] - twiceCosine;
        }

        var cosine = Half * twiceCosine;
        if (oddOrder)
        {
            q *= coefficients[^1] - twiceCosine;
            return (p * p * (1 - cosine) * (1 + cosine)) + (q * q * Quarter);
        }

        return ((p * p * (1 - cosine)) + (q * q * (1 + cosine))) * Half;
    }
}
