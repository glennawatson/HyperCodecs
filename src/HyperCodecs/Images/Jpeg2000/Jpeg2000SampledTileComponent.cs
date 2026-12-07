// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A tile-component's distinct sampling and coefficient storage.</summary>
/// <param name="Bounds">The full tile-component bounds.</param>
/// <param name="ReducedBounds">The tile-component bounds at the requested resolution.</param>
/// <param name="Offset">The first coefficient in the tile workspace.</param>
/// <param name="Horizontal">The horizontal reference-grid spacing.</param>
/// <param name="Vertical">The vertical reference-grid spacing.</param>
/// <param name="Coding">The effective component coding parameters.</param>
internal readonly record struct Jpeg2000SampledTileComponent(Jpeg2000Bounds Bounds, Jpeg2000Bounds ReducedBounds, int Offset, int Horizontal, int Vertical, Jpeg2000HeaderCoding Coding)
{
    /// <summary>Gets the area of the reduced tile.</summary>
    internal int Length => ReducedBounds.Size.Width * ReducedBounds.Size.Height;
}
