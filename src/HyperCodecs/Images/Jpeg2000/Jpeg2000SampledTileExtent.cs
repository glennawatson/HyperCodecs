// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The combined plane length and maximum decomposition count.</summary>
/// <param name="Length">The workspace slots used by the tile.</param>
/// <param name="Levels">The largest number of decompositions in a tile-component.</param>
internal readonly record struct Jpeg2000SampledTileExtent(int Length, int Levels);
