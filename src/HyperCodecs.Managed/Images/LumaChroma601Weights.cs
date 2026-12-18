// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Q16 coefficients for full-range Rec. 601 RGB to YCbCr conversion.</summary>
internal static class LumaChroma601Weights
{
    /// <summary>The number of fractional bits in the coefficients.</summary>
    internal const int WeightBits = 16;

    /// <summary>The bias used to round a fixed-point conversion.</summary>
    internal const int Round = 1 << (WeightBits - 1);

    /// <summary>The luma contribution of red.</summary>
    internal const int LumaRed = 19_595;

    /// <summary>The luma contribution of green.</summary>
    internal const int LumaGreen = 38_470;

    /// <summary>The luma contribution of blue.</summary>
    internal const int LumaBlue = 7_471;

    /// <summary>The contribution of red to blue chroma.</summary>
    internal const int BlueDifferenceRed = -11_059;

    /// <summary>The contribution of green to blue chroma.</summary>
    internal const int BlueDifferenceGreen = -21_709;

    /// <summary>The contribution of green to red chroma.</summary>
    internal const int RedDifferenceGreen = -27_439;

    /// <summary>The contribution of blue to red chroma.</summary>
    internal const int RedDifferenceBlue = -5_329;

    /// <summary>The weight of the channel whose difference is encoded.</summary>
    internal const int PositiveChromaWeight = Round;
}
