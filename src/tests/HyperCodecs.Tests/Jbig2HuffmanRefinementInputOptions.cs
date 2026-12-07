// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The selected fixture properties.</summary>
/// <param name="Count">The number of refinements before the last direct symbol.</param>
/// <param name="Compact">Whether to use the ten-pixel template.</param>
/// <param name="Custom">Whether to use custom X and size Huffman tables.</param>
/// <param name="Seed">The pattern variation.</param>
/// <param name="LengthDelta">The change to declare in each block's length.</param>
internal readonly record struct Jbig2HuffmanRefinementInputOptions(int Count, bool Compact, bool Custom, int Seed, int LengthDelta)
{
    /// <summary>Gets a value indicating whether to use table B.15 for the standard deltas.</summary>
    internal bool WideDeltas { get; init; }
}
