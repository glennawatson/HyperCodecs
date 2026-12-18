// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Describes the inclusive zigzag coefficient range in a JPEG scan header.</summary>
/// <param name="First">The first zigzag coefficient index.</param>
/// <param name="Last">The last zigzag coefficient index.</param>
internal readonly record struct JpegEncoderBand(byte First, byte Last)
{
    /// <summary>The last coefficient of the low-frequency detail scan.</summary>
    private const byte LowFrequencyLast = 5;

    /// <summary>Gets the single band of a sequential scan.</summary>
    internal static JpegEncoderBand Sequential => new(0, JpegDiscreteCosineTransformOrder.Coefficients - 1);

    /// <summary>Gets the first small detail band, which refines the average preview.</summary>
    internal static JpegEncoderBand LowDetail => new(1, LowFrequencyLast);

    /// <summary>Gets the remaining detail band, which completes all coefficients.</summary>
    internal static JpegEncoderBand HighDetail => new(LowFrequencyLast + 1, JpegDiscreteCosineTransformOrder.Coefficients - 1);

    /// <summary>Gets a bit at each coefficient selected by the band.</summary>
    internal ulong Mask => (ulong.MaxValue >> (JpegDiscreteCosineTransformOrder.Coefficients - 1 - Last)) & (ulong.MaxValue << First);

    /// <summary>Gets the point transform of the scan, or zero for full precision.</summary>
    internal JpegSuccessiveApproximation Approximation { get; init; }

    /// <summary>Builds the scan's average and detail table selectors (T.81 B.2.3).</summary>
    /// <param name="pair">The common index of the two tables.</param>
    /// <returns>The packed average and detail selectors, with unused selectors set to zero.</returns>
    internal byte Selectors(int pair)
    {
        var constantCoefficientSelector = First == 0 && Approximation.High == 0 ? pair << JpegHeader.NibbleBits : 0;
        return (byte)(constantCoefficientSelector | (Last != 0 ? pair : 0));
    }
}
