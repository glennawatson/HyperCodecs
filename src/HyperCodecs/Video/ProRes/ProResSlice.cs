// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.ProRes;

/// <summary>One group of consecutive macroblocks on the same row.</summary>
/// <param name="X">The starting macroblock column.</param>
/// <param name="Y">The macroblock row.</param>
/// <param name="Macroblocks">The number of macroblocks in this slice.</param>
internal readonly record struct ProResSlice(int X, int Y, int Macroblocks);
