// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>A colour matrix laid out for planes: the weights of each output colour channel and the alpha factor.</summary>
/// <param name="Red">The red output's weights.</param>
/// <param name="Green">The green output's weights.</param>
/// <param name="Blue">The blue output's weights.</param>
/// <param name="Alpha">The alpha factor, repeated across a vector.</param>
[DebuggerDisplay("ColorMatrixWeights Red {Red}, Green {Green}, Blue {Blue}, Alpha {Alpha}")]
internal readonly record struct ColorMatrixWeights(ColorMatrixChannel Red, ColorMatrixChannel Green, ColorMatrixChannel Blue, Vector256<float> Alpha)
{
    /// <summary>The index of the blue channel.</summary>
    private const int BlueIndex = 2;

    /// <summary>Lays out the columns for planes.</summary>
    /// <param name="columns">The columns.</param>
    /// <returns>The weights.</returns>
    internal static ColorMatrixWeights From(in ColorMatrixColumns columns) =>
        new(
            ColorMatrixChannel.Of(columns, 0),
            ColorMatrixChannel.Of(columns, 1),
            ColorMatrixChannel.Of(columns, BlueIndex),
            Vector256.Create(columns.FromAlpha.GetElement(FramePixel.AlphaIndex)));
}
