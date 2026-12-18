// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The projection from a reduced component lattice to the absolute tile scan.</summary>
/// <param name="Tile">The full tile bounds in the reference grid.</param>
/// <param name="Horizontal">The horizontal reference-grid distance per reduced sample.</param>
/// <param name="Vertical">The vertical reference-grid distance per reduced sample.</param>
internal readonly record struct Jpeg2000PositionOrderProjection(Jpeg2000Bounds Tile, ulong Horizontal, ulong Vertical);
