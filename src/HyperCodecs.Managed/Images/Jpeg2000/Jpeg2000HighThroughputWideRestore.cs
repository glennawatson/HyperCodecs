// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Restores 64-bit high throughput coefficients to their bit-plane, region and quantizer (T.814 7.6 and T.800 E.1 and H.1).</summary>
internal static class Jpeg2000HighThroughputWideRestore
{
    /// <summary>Region shifts at or above this cannot apply to a magnitude of at most 61 bits.</summary>
    private const int UnreachableShift = 62;

    /// <summary>Replaces each decoded value with a 64-bit integer, or the bits of a binary64 for irreversible coding.</summary>
    /// <param name="block">The cleanup coefficients, with refinement tags when <see cref="Jpeg2000HighThroughputSetPosition.Refined"/> is set.</param>
    /// <param name="precision">The subband quantizer and Maxshift.</param>
    /// <param name="position">The cleanup bit-plane and whether refinement tags are present.</param>
    /// <param name="token">Cancels restoration.</param>
    internal static void Restore(Jpeg2000HighThroughputRectangle<long> block, Jpeg2000QuantizationParameters precision, Jpeg2000HighThroughputSetPosition position, CancellationToken token)
    {
        const double Half = 0.5;
        var region = precision.RegionShift is > 0 and < UnreachableShift ? 1L << precision.RegionShift : long.MaxValue;
        var quantizer = new WideQuantizer(region, precision.RegionShift, precision.Scale * Half);
        for (var y = 0; y < block.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = block.GetRow(y);
            for (var x = 0; x < row.Length; x++)
            {
                var signed = row[x];
                row[x] = signed == 0 ? 0 : RestoreSample(signed, position, quantizer);
            }
        }
    }

    /// <summary>Restores one nonzero coefficient.</summary>
    /// <param name="signed">The signed decoded value.</param>
    /// <param name="position">The cleanup bit-plane and tag state.</param>
    /// <param name="quantizer">The Maxshift threshold and half quantization step.</param>
    /// <returns>The integer coefficient, or the bits of the binary64 coefficient.</returns>
    private static long RestoreSample(long signed, Jpeg2000HighThroughputSetPosition position, WideQuantizer quantizer)
    {
        var sample = Locate(Math.Abs(signed), position);
        if (sample.Magnitude >= quantizer.Region)
        {
            sample = new(sample.Magnitude >> quantizer.Shift, Math.Max(0, sample.Known - quantizer.Shift));
        }

        var value = signed < 0 ? -sample.Magnitude : sample.Magnitude;
        return quantizer.HalfScale == 0 ? value : Dequantize(value, sample.Known, quantizer.HalfScale);
    }

    /// <summary>Places the cleanup magnitude and any refinement bit at their absolute bit positions.</summary>
    /// <param name="bits">The absolute decoded value, including tags when refined.</param>
    /// <param name="position">The cleanup bit-plane and tag state.</param>
    /// <returns>The magnitude and the lowest decoded bit position.</returns>
    private static WideSample Locate(long bits, Jpeg2000HighThroughputSetPosition position)
    {
        var plane = position.Plane;
        if (!position.Refined)
        {
            return new(bits << plane, plane);
        }

        var magnitude = ((bits >> Jpeg2000HighThroughputRefinement.TagBits) << plane) | (((bits >> 1) & 1) << (plane - 1));
        return new(magnitude, plane - (int)(bits & 1));
    }

    /// <summary>Applies the quantizer at the midpoint of the coefficient's remaining interval (T.800 E-6).</summary>
    /// <param name="value">The signed quantized coefficient.</param>
    /// <param name="known">The lowest decoded bit position.</param>
    /// <param name="halfScale">Half of the subband quantization step.</param>
    /// <returns>The bits of the binary64 coefficient.</returns>
    private static long Dequantize(long value, int known, double halfScale)
    {
        var midpoint = (double)(1L << known);
        return BitConverter.DoubleToInt64Bits(((double)value + value + (value < 0 ? -midpoint : midpoint)) * halfScale);
    }

    /// <summary>The per-band values shared by every coefficient.</summary>
    /// <param name="Region">The smallest magnitude that belongs to the Maxshift region.</param>
    /// <param name="Shift">The Maxshift bit count.</param>
    /// <param name="HalfScale">Half of the quantization step, or zero for reversible coding.</param>
    private readonly record struct WideQuantizer(long Region, int Shift, double HalfScale);

    /// <summary>One coefficient's magnitude and the lowest bit position the decoded passes supplied.</summary>
    /// <param name="Magnitude">The unsigned magnitude at its absolute bit positions.</param>
    /// <param name="Known">The lowest decoded bit position.</param>
    private readonly record struct WideSample(long Magnitude, int Known);
}
