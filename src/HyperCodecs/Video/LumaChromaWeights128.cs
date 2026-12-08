// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video;

/// <summary>The weights of a <see cref="ColorMatrix"/> spread across the lanes of 128 bit vectors.</summary>
/// <param name="Offset">The luma value that is black.</param>
/// <param name="Scale">The weight of luma.</param>
/// <param name="RedFromChromaRed">The weight of Cr in red.</param>
/// <param name="GreenFromChromaBlue">The weight of Cb in green.</param>
/// <param name="GreenFromChromaRed">The weight of Cr in green.</param>
/// <param name="BlueFromChromaBlue">The weight of Cb in blue.</param>
internal readonly record struct LumaChromaWeights128(
    Vector128<int> Offset,
    Vector128<int> Scale,
    Vector128<int> RedFromChromaRed,
    Vector128<int> GreenFromChromaBlue,
    Vector128<int> GreenFromChromaRed,
    Vector128<int> BlueFromChromaBlue)
{
    /// <summary>Spreads the weights of a matrix across vector lanes.</summary>
    /// <param name="matrix">The weights.</param>
    /// <returns>The lanes.</returns>
    internal static LumaChromaWeights128 From(in ColorMatrix matrix) => new(
        Vector128.Create(matrix.LumaOffset),
        Vector128.Create(matrix.LumaScale),
        Vector128.Create(matrix.RedFromChromaRed),
        Vector128.Create(matrix.GreenFromChromaBlue),
        Vector128.Create(matrix.GreenFromChromaRed),
        Vector128.Create(matrix.BlueFromChromaBlue));

    /// <summary>Converts four pixels.</summary>
    /// <param name="luma">The luma samples.</param>
    /// <param name="chromaBlue">The Cb samples, one for each pixel.</param>
    /// <param name="chromaRed">The Cr samples, one for each pixel.</param>
    /// <returns>The pixels, as blue in the lowest byte of each lane and alpha in the highest.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Vector128<int> Pixels(Vector128<int> luma, Vector128<int> chromaBlue, Vector128<int> chromaRed)
    {
        var blueDifference = chromaBlue - Vector128.Create(LumaChromaConstants.ColorCentre);
        var redDifference = chromaRed - Vector128.Create(LumaChromaConstants.ColorCentre);
        var common = ((luma - Offset) * Scale) + Vector128.Create(LumaChromaConstants.Rounding);
        var red = Channel(common + (redDifference * RedFromChromaRed));
        var green = Channel(common + (blueDifference * GreenFromChromaBlue) + (redDifference * GreenFromChromaRed));
        var blue = Channel(common + (blueDifference * BlueFromChromaBlue));
        return blue | Vector128.ShiftLeft(green, LumaChromaConstants.GreenShift) | Vector128.ShiftLeft(red, LumaChromaConstants.RedShift) | Vector128.Create(LumaChromaConstants.OpaqueAlpha);
    }

    /// <summary>Drops the fractional bits of a channel and keeps it within a byte.</summary>
    /// <param name="value">The channel with its fractional bits.</param>
    /// <returns>The channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<int> Channel(Vector128<int> value) =>
        Vector128.Min(Vector128.Max(Vector128.ShiftRightArithmetic(value, LumaChromaConstants.FractionBits), Vector128<int>.Zero), Vector128.Create(LumaChromaConstants.ChannelMaximum));
}
