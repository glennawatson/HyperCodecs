// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>The weights one output colour channel takes from each input plane, repeated across a vector.</summary>
/// <param name="FromRed">The weight of the red plane.</param>
/// <param name="FromGreen">The weight of the green plane.</param>
/// <param name="FromBlue">The weight of the blue plane.</param>
/// <param name="FromAlpha">The weight of the alpha plane, which carries the offset.</param>
[DebuggerDisplay("ColorMatrixChannel FromRed {FromRed}, FromGreen {FromGreen}, FromBlue {FromBlue}, FromAlpha {FromAlpha}")]
internal readonly record struct ColorMatrixChannel(Vector256<float> FromRed, Vector256<float> FromGreen, Vector256<float> FromBlue, Vector256<float> FromAlpha)
{
    /// <summary>Picks one output channel's weights out of the columns.</summary>
    /// <param name="columns">The columns.</param>
    /// <param name="channel">The output channel index.</param>
    /// <returns>The channel's weights.</returns>
    internal static ColorMatrixChannel Of(in ColorMatrixColumns columns, int channel) =>
        new(
            Vector256.Create(columns.FromRed.GetElement(channel)),
            Vector256.Create(columns.FromGreen.GetElement(channel)),
            Vector256.Create(columns.FromBlue.GetElement(channel)),
            Vector256.Create(columns.FromAlpha.GetElement(channel)));
}
