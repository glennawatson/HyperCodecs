// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The weights that combine the predictions of a block.</summary>
/// <param name="Explicit">Whether weights apply; otherwise predictions are used as they are or averaged.</param>
/// <param name="Denominator">The log base 2 of the denominator of the weights.</param>
/// <param name="Weight0">The weight of the list 0 prediction, or of the only prediction.</param>
/// <param name="Weight1">The weight of the list 1 prediction.</param>
/// <param name="Offset0">The offset of the list 0 prediction, or of the only prediction.</param>
/// <param name="Offset1">The offset of the list 1 prediction.</param>
internal readonly record struct H264FullWeights(bool Explicit, int Denominator, int Weight0, int Weight1, int Offset0, int Offset1)
{
    /// <summary>Gets the weights of a block that is not weighted.</summary>
    internal static H264FullWeights Default => new(false, 0, 0, 0, 0, 0);
}
