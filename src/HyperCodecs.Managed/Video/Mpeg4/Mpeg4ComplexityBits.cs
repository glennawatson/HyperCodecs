// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The number of complexity estimation bits each picture header carries, which the decoder skips.</summary>
/// <param name="Intra">The bits every picture carries.</param>
/// <param name="Predicted">The extra bits predicted and bidirectional pictures carry.</param>
/// <param name="Bidirectional">The extra bits bidirectional pictures carry.</param>
internal readonly record struct Mpeg4ComplexityBits(int Intra, int Predicted, int Bidirectional)
{
    /// <summary>Adds the bits of two groups of estimates.</summary>
    /// <param name="left">The first group.</param>
    /// <param name="right">The second group.</param>
    /// <returns>The total.</returns>
    public static Mpeg4ComplexityBits operator +(Mpeg4ComplexityBits left, Mpeg4ComplexityBits right) =>
        new(left.Intra + right.Intra, left.Predicted + right.Predicted, left.Bidirectional + right.Bidirectional);
}
