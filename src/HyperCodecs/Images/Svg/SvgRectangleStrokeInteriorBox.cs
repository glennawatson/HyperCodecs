// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>The half-open region strictly inside the stroke of a rectangle.</summary>
/// <param name="Minimum">The included inner edges.</param>
/// <param name="Maximum">The excluded inner edges.</param>
internal readonly record struct SvgRectangleStrokeInteriorBox(Vector2 Minimum, Vector2 Maximum);
