// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A synthetic codestream and an independent decode source for its override tile.</summary>
/// <param name="Data">The synthetic tiled codestream.</param>
/// <param name="ModifiedReference">The override tile as a standalone codestream, with its own main defaults.</param>
/// <param name="First">The first SOT offset.</param>
/// <param name="Continuation">The second part of the override tile, if present.</param>
/// <param name="MarkersLength">The combined length of the first tile-part's overriding markers.</param>
internal readonly record struct Jpeg2000TileDefaultInputSample(byte[] Data, byte[] ModifiedReference, int First, int Continuation, int MarkersLength)
{
    /// <summary>Gets the start of the first tile-part's parameter markers.</summary>
    internal int MarkersStart => First + Jpeg2000TileDefaultInput.StartOfTilePartLength;
}
