// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The weights that combine two predictions of one colour plane.</summary>
/// <param name="First">The weight of the list 0 prediction.</param>
/// <param name="Second">The weight of the list 1 prediction.</param>
/// <param name="Offset">The sum of the two offsets.</param>
/// <param name="LogDenominator">The log2 of the denominator.</param>
/// <param name="Weighted">Whether the weights apply; when not, the two predictions are averaged.</param>
internal readonly record struct H264PlaneWeights(int First, int Second, int Offset, int LogDenominator, bool Weighted);
