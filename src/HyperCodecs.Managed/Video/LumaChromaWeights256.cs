// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>The weights of a <see cref="ColorMatrix"/> spread across the lanes of 256 bit vectors.</summary>
/// <param name="Offset">The luma value that is black.</param>
/// <param name="Scale">The weight of luma.</param>
/// <param name="RedFromChromaRed">The weight of Cr in red.</param>
/// <param name="GreenFromChromaBlue">The weight of Cb in green.</param>
/// <param name="GreenFromChromaRed">The weight of Cr in green.</param>
/// <param name="BlueFromChromaBlue">The weight of Cb in blue.</param>
internal readonly record struct LumaChromaWeights256(
    Vector256<int> Offset,
    Vector256<int> Scale,
    Vector256<int> RedFromChromaRed,
    Vector256<int> GreenFromChromaBlue,
    Vector256<int> GreenFromChromaRed,
    Vector256<int> BlueFromChromaBlue)
{
    /// <summary>Spreads the weights of a matrix across vector lanes.</summary>
    /// <param name="matrix">The weights.</param>
    /// <returns>The lanes.</returns>
    internal static LumaChromaWeights256 From(in ColorMatrix matrix) => new(
        Vector256.Create(matrix.LumaOffset),
        Vector256.Create(matrix.LumaScale),
        Vector256.Create(matrix.RedFromChromaRed),
        Vector256.Create(matrix.GreenFromChromaBlue),
        Vector256.Create(matrix.GreenFromChromaRed),
        Vector256.Create(matrix.BlueFromChromaBlue));

    /// <summary>Converts eight pixels.</summary>
    /// <param name="luma">The luma samples.</param>
    /// <param name="chromaBlue">The Cb samples, one for each pixel.</param>
    /// <param name="chromaRed">The Cr samples, one for each pixel.</param>
    /// <returns>The pixels, as blue in the lowest byte of each lane and alpha in the highest.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector256<int> Pixels(Vector256<int> luma, Vector256<int> chromaBlue, Vector256<int> chromaRed)
    {
        var blueDifference = chromaBlue - Vector256.Create(LumaChromaConstants.ColorCentre);
        var redDifference = chromaRed - Vector256.Create(LumaChromaConstants.ColorCentre);
        var common = ((luma - Offset) * Scale) + Vector256.Create(LumaChromaConstants.Rounding);
        var red = Channel(common + (redDifference * RedFromChromaRed));
        var green = Channel(common + (blueDifference * GreenFromChromaBlue) + (redDifference * GreenFromChromaRed));
        var blue = Channel(common + (blueDifference * BlueFromChromaBlue));
        return blue | Vector256.ShiftLeft(green, LumaChromaConstants.GreenShift) | Vector256.ShiftLeft(red, LumaChromaConstants.RedShift) | Vector256.Create(LumaChromaConstants.OpaqueAlpha);
    }

    /// <summary>Drops the fractional bits of a channel and keeps it within a byte.</summary>
    /// <param name="value">The channel with its fractional bits.</param>
    /// <returns>The channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Channel(Vector256<int> value) =>
        Vector256.Min(Vector256.Max(Vector256.ShiftRightArithmetic(value, LumaChromaConstants.FractionBits), Vector256<int>.Zero), Vector256.Create(LumaChromaConstants.ChannelMaximum));
}
