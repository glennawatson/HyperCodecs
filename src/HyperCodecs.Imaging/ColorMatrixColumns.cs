// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// A colour matrix rearranged for premultiplied pixels: the weight each input channel adds to every output channel, with the alpha
/// factor folded in. The output is red × <see cref="FromRed"/> + green × <see cref="FromGreen"/> + blue × <see cref="FromBlue"/> +
/// alpha × <see cref="FromAlpha"/>, added in that order, which equals the straight matrix applied and multiplied by the new alpha.
/// </summary>
/// <param name="FromRed">The weights of the input red, alpha lane zero.</param>
/// <param name="FromGreen">The weights of the input green, alpha lane zero.</param>
/// <param name="FromBlue">The weights of the input blue, alpha lane zero.</param>
/// <param name="FromAlpha">The offsets, and the alpha factor in the alpha lane.</param>
[DebuggerDisplay("ColorMatrixColumns FromRed {FromRed}, FromGreen {FromGreen}, FromBlue {FromBlue}, FromAlpha {FromAlpha}")]
internal readonly record struct ColorMatrixColumns(Vector128<float> FromRed, Vector128<float> FromGreen, Vector128<float> FromBlue, Vector128<float> FromAlpha)
{
    /// <summary>Rearranges a matrix into columns.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The columns.</returns>
    internal static ColorMatrixColumns From(in ImageColorMatrix matrix)
    {
        var (red, green, blue, alpha) = matrix;
        return new(
            Vector128.Create(red.Red, green.Red, blue.Red, 0) * alpha,
            Vector128.Create(red.Green, green.Green, blue.Green, 0) * alpha,
            Vector128.Create(red.Blue, green.Blue, blue.Blue, 0) * alpha,
            Vector128.Create(red.Offset, green.Offset, blue.Offset, 1) * alpha);
    }
}
