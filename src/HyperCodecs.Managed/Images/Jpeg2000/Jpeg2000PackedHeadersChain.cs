// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The first and last positions of a chain in the fragment table, or zero for an empty chain.</summary>
/// <param name="Start">The one-based head position.</param>
/// <param name="End">The one-based tail position.</param>
internal readonly record struct Jpeg2000PackedHeadersChain(int Start, int End);
