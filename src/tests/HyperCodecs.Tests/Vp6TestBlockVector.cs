// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>How one luma block of a four-vector macroblock gets its vector.</summary>
/// <param name="CodedMode">The two-bit block mode: 0 no vector, 1 coded delta, 2 nearest, 3 near.</param>
/// <param name="DeltaX">The coded horizontal delta, for mode 1.</param>
/// <param name="DeltaY">The coded vertical delta, for mode 1.</param>
internal readonly record struct Vp6TestBlockVector(int CodedMode, int DeltaX, int DeltaY);
