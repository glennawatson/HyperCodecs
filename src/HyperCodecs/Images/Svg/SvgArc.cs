// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>An elliptical arc described by its endpoints.</summary>
/// <param name="Start">The current point.</param>
/// <param name="End">The endpoint of the arc.</param>
/// <param name="Radii">The radii along the ellipse's local axes.</param>
/// <param name="Rotation">The ellipse's rotation in degrees.</param>
/// <param name="Large">Whether to select the greater arc.</param>
/// <param name="Sweep">Whether to sweep in the positive angular direction.</param>
internal readonly record struct SvgArc(Vector2 Start, Vector2 End, Vector2 Radii, float Rotation, bool Large, bool Sweep);
