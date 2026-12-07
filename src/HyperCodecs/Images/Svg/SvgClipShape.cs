// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>A clip child with its winding rule and optional local clip.</summary>
/// <param name="Contours">The child outline, or null when its edges define the entire silhouette.</param>
/// <param name="Minimum">The included left and top edges in the child's own coordinates.</param>
/// <param name="Maximum">The excluded right and bottom edges in the child's own coordinates.</param>
/// <param name="Inverse">The map from device space directly to the child.</param>
/// <param name="EvenOdd">Whether winding parity defines the interior.</param>
/// <param name="Intersection">The other clip applied before this silhouette enters the union.</param>
internal sealed record SvgClipShape(List<SvgContour>? Contours, Vector2 Minimum, Vector2 Maximum, Matrix3x2 Inverse, bool EvenOdd, SvgClipPath? Intersection);
