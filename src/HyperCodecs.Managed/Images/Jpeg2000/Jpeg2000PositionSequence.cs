// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The parameters shared by the position-ordered resolution cursors.</summary>
/// <param name="Tile">The nonempty tile on the reference grid.</param>
/// <param name="Components">The number of components.</param>
/// <param name="Progression">The position-based packet order.</param>
internal readonly record struct Jpeg2000PositionSequence(Jpeg2000Bounds Tile, int Components, Jpeg2000Progression Progression);
