// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The chroma weights and offsets for one reference picture.</summary>
/// <param name="BlueWeight">The Cb weight.</param>
/// <param name="BlueOffset">The Cb offset.</param>
/// <param name="RedWeight">The Cr weight.</param>
/// <param name="RedOffset">The Cr offset.</param>
internal readonly record struct H264ChromaWeights(int BlueWeight, int BlueOffset, int RedWeight, int RedOffset)
{
    /// <summary>Gets the weights of a picture that has none sent: a weight of 1 and no offset.</summary>
    /// <param name="log2Denominator">The log2 of the denominator.</param>
    /// <returns>The weights.</returns>
    internal static H264ChromaWeights Default(int log2Denominator) => new(1 << log2Denominator, 0, 1 << log2Denominator, 0);
}
