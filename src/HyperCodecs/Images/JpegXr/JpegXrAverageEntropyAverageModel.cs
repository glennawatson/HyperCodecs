// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>The adaptive refinement width and prefix table for one channel group.</summary>
/// <param name="Bits">The number of low bits read directly for each coefficient.</param>
/// <param name="State">The accumulator that controls the refinement width.</param>
/// <param name="Discriminant">The accumulator that selects a prefix table.</param>
/// <param name="SecondTable">Whether the second prefix table is active.</param>
internal readonly record struct JpegXrAverageEntropyAverageModel(int Bits, int State, int Discriminant, bool SecondTable);
