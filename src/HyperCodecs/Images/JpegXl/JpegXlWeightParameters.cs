// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads the coefficient and error weights for the Modular weighted predictor.</summary>
internal static class JpegXlWeightParameters
{
    /// <summary>The number of coefficients and predictor weights.</summary>
    internal const int Length = 11;

    /// <summary>Gets the default coefficients followed by the four predictor weights.</summary>
    private static ReadOnlySpan<byte> Defaults => [0x10, 0x0A, 0x07, 0x07, 0x07, 0x00, 0x00, 0x0D, 0x0C, 0x0C, 0x0C];

    /// <summary>Reads the weighted predictor parameters, or copies their defaults.</summary>
    /// <param name="bits">The Modular group reader.</param>
    /// <param name="parameters">The destination for the coefficients and predictor weights.</param>
    internal static void Read(ref JpegXlBits bits, scoped Span<byte> parameters)
    {
        const int CoefficientCount = 7;
        const int CoefficientBits = 5;
        const int WeightBits = 4;
        if (bits.Flag())
        {
            Defaults.CopyTo(parameters);
            return;
        }

        for (var index = 0; index < parameters.Length; index++)
        {
            parameters[index] = (byte)bits.Read(index < CoefficientCount ? CoefficientBits : WeightBits);
        }
    }
}
