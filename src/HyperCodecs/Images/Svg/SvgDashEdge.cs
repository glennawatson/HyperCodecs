// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>An outline edge with the dash phase and corner state computed once for all samples.</summary>
/// <param name="Start">The edge's initial point.</param>
/// <param name="Tangent">The unit direction, or the positive X direction for a point.</param>
/// <param name="Length">The length of the edge in user coordinates.</param>
/// <param name="Phase">The position in the dash cycle at the beginning of the edge.</param>
/// <param name="Incoming">The preceding unit tangent for a joined corner, or zero.</param>
/// <param name="Flags">The edge's location in its subpath and any endpoint caps.</param>
internal readonly record struct SvgDashEdge(Vector2 Start, Vector2 Tangent, float Length, double Phase, Vector2 Incoming, SvgDashEdgeFlags Flags)
{
    /// <summary>Gets the device bounds of the edge including all possible caps and joins.</summary>
    internal SvgRasterSvgBounds Bounds { get; init; }
}
