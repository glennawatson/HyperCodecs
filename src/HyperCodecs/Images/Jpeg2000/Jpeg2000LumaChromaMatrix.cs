// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the chroma terms of a full-range JPEG 2000 luma/chroma conversion.</summary>
/// <param name="RedFromChromaBlue">The Cb contribution to red.</param>
/// <param name="RedFromChromaRed">The Cr contribution to red.</param>
/// <param name="GreenFromChromaBlue">The Cb contribution to green.</param>
/// <param name="GreenFromChromaRed">The Cr contribution to green.</param>
/// <param name="BlueFromChromaBlue">The Cb contribution to blue.</param>
/// <param name="BlueFromChromaRed">The Cr contribution to blue.</param>
[DebuggerDisplay("Red: {RedFromChromaBlue}, {RedFromChromaRed}; Green: {GreenFromChromaBlue}, {GreenFromChromaRed}; Blue: {BlueFromChromaBlue}, {BlueFromChromaRed}")]
internal readonly record struct Jpeg2000LumaChromaMatrix(
    float RedFromChromaBlue,
    float RedFromChromaRed,
    float GreenFromChromaBlue,
    float GreenFromChromaRed,
    float BlueFromChromaBlue,
    float BlueFromChromaRed)
{
    /// <summary>IEC 61966-2-1 Amd.1 Annex F, F.3, for sYCC code values up to eight bits.</summary>
    private static readonly Jpeg2000LumaChromaMatrix Sycc = new(0F, 1.4020F, -0.3441F, -0.7141F, 1.7720F, 0F);

    /// <summary>The higher precision sYCC matrix in F.3′, recommended for more than eight bits per sample.</summary>
    private static readonly Jpeg2000LumaChromaMatrix WideSycc = new(0.000037F, 1.401988F, -0.344113F, -0.714104F, 1.771978F, 0.000135F);

    /// <summary>PIMA 7667 Annex B equation B9, followed by compatibility clipping to sRGB as in A.3.</summary>
    private static readonly Jpeg2000LumaChromaMatrix ExtendedSycc = new(0F, 2.804F, -0.6882F, -1.4282F, 3.5440F, 0.0003F);

    /// <summary>Selects the inverse matrix defined by the enumerated colour space.</summary>
    /// <param name="colorSpace">The selected sYCC or e-sYCC declaration.</param>
    /// <param name="widestRange">The largest unsigned channel value after applying any palette.</param>
    /// <returns>The conversion to nonlinear RGB before display clipping.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The colour space is not sYCC or e-sYCC.</exception>
    internal static Jpeg2000LumaChromaMatrix Select(Jpeg2000ColorSpace colorSpace, long widestRange) => colorSpace switch
    {
        Jpeg2000ColorSpace.Sycc when widestRange > byte.MaxValue => WideSycc,
        Jpeg2000ColorSpace.Sycc => Sycc,
        Jpeg2000ColorSpace.ExtendedSycc => ExtendedSycc,
        _ => throw new ArgumentOutOfRangeException(nameof(colorSpace)),
    };
}
