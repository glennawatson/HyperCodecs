// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>An unrounded rectangle or a set of general contours in local coordinates.</summary>
/// <param name="Contours">The general outlines, if any.</param>
/// <param name="Rectangle">The rectangle before transformation, if any.</param>
internal readonly record struct SvgShape(List<SvgContour>? Contours, SvgViewBox? Rectangle)
{
    /// <summary>Gets the author's calibrated path length, or NaN if absent.</summary>
    internal float PathLength { get; init; }

    /// <summary>Gets the geometry of a rounded fill, when the contour comes from a rectangle.</summary>
    internal SvgRoundedFill? RoundedFill { get; init; }
}
