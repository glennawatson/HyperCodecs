// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>A polyline whose closing edge may also be stroked.</summary>
/// <param name="Points">The positions in local user coordinates.</param>
/// <param name="Closed">Whether the stroke connects the last point to the first.</param>
internal readonly record struct SvgContour(List<Vector2> Points, bool Closed);
