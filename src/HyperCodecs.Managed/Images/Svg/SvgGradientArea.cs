// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>An affine axis or a family of interpolating radial circles.</summary>
/// <param name="Radial">Whether this is a radial gradient.</param>
/// <param name="Start">The axis origin or focal centre.</param>
/// <param name="Delta">The direction toward the end of the gradient.</param>
/// <param name="Radius">The starting radius of a radial gradient.</param>
/// <param name="RadiusGrowth">The difference between the starting and ending radii.</param>
internal readonly record struct SvgGradientArea(bool Radial, Vector2 Start, Vector2 Delta, float Radius, float RadiusGrowth);
