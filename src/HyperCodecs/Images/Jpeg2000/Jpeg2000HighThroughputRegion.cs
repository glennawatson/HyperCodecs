// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Realigns Maxshift magnitudes before applying the high throughput reconstruction interval (T.814 7.6 and T.800 H.1).</summary>
internal static class Jpeg2000HighThroughputRegion
{
    /// <summary>The number of value bits in a signed working coefficient.</summary>
    private const int CoefficientBits = (sizeof(int) * 8) - 1;

    /// <summary>Restores region and background values directly in the cleanup workspace.</summary>
    /// <param name="block">The signed cleanup or tagged refinement coefficients.</param>
    /// <param name="precision">The band quantizer and region shift.</param>
    /// <param name="plane">The coded cleanup bit-plane.</param>
    /// <param name="refined">Whether the workspace carries refinement tags.</param>
    /// <param name="token">Cancels coefficient restoration.</param>
    internal static void Restore(Jpeg2000HighThroughputRectangle<int> block, Jpeg2000QuantizationParameters precision, int plane, bool refined, CancellationToken token)
    {
        var lowest = refined ? plane - 1 : plane;
        for (var y = 0; y < block.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var row = block.GetRow(y);
            for (var x = 0; x < row.Length; x++)
            {
                var signed = row[x];
                if (signed == 0)
                {
                    continue;
                }

                var bits = Math.Abs(signed);
                row[x] = RestoreSample(refined ? bits >> 1 : bits, lowest, refined ? plane - (bits & 1) : plane, signed < 0, precision);
            }
        }
    }

    /// <summary>Classifies a coded magnitude without materializing its potentially very large shifted value.</summary>
    /// <param name="magnitude">The available magnitude bits without the refinement indicator.</param>
    /// <param name="lowest">The coded position of the low bit of the magnitude.</param>
    /// <param name="known">The last decoded position for this coefficient.</param>
    /// <param name="negative">Whether the coefficient is negative.</param>
    /// <param name="precision">The declared Maxshift and quantizer.</param>
    /// <returns>The reconstructed integer or binary32 coefficient.</returns>
    /// <exception cref="InvalidDataException">The normalized value exceeds the supported coefficient range.</exception>
    private static int RestoreSample(int magnitude, int lowest, int known, bool negative, Jpeg2000QuantizationParameters precision)
    {
        var top = BitOperations.Log2((uint)magnitude) + lowest;
        var shift = top >= precision.RegionShift ? precision.RegionShift : 0;
        if (top - shift >= CoefficientBits - 1)
        {
            throw new InvalidDataException("JPEG 2000 HT region coefficient exceeds the supported magnitude range.");
        }

        var position = lowest - shift;
        var normalized = position < 0 ? magnitude >> -position : magnitude << position;
        var value = negative ? -normalized : normalized;
        if (precision.Scale == 0)
        {
            return value;
        }

        var reconstruction = Jpeg2000QuantizationReconstruction.AtPlane(Math.Max(0, known - shift), false, precision.Scale);
        return BitConverter.SingleToInt32Bits(Jpeg2000Quantization.ReconstructSample(value, reconstruction));
    }
}
