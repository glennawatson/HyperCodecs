// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The reference indices and predicted vectors that spatial direct prediction picked for a macroblock (clause 8.4.1.2.2).</summary>
/// <param name="First">The reference index of list 0.</param>
/// <param name="Second">The reference index of list 1.</param>
/// <param name="Predicted">The predicted vectors of the two lists.</param>
/// <param name="ShortTerm">Whether the first picture of list 1 is a short-term reference.</param>
internal readonly record struct H264FullSpatialChoice(int First, int Second, H264FullVectorPair Predicted, bool ShortTerm)
{
    /// <summary>Gets the vectors a block uses when its co-located block is still, which zeroes the lists whose reference index is 0.</summary>
    internal H264FullVectorPair WhenStill => new(First == 0 ? default : Predicted.First, Second == 0 ? default : Predicted.Second);
}
