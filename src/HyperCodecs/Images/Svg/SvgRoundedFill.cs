// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>The outer box and rounding radii used to avoid winding tests away from rounded corners.</summary>
/// <param name="Bounds">The box before cutting any corners.</param>
/// <param name="Radii">The horizontal and vertical radii of its corners.</param>
internal readonly record struct SvgRoundedFill(SvgViewBox Bounds, Vector2 Radii)
{
    /// <summary>Classifies all visible lanes other than those in the four curved corners.</summary>
    /// <param name="samples">The user-space sample positions.</param>
    /// <param name="clip">The visible lanes.</param>
    /// <param name="covered">Receives the lanes wholly inside the two rectangular fill strips.</param>
    /// <returns>True when no visible lane needs a contour test.</returns>
    internal bool TryCover(SvgSamples samples, uint clip, out uint covered)
    {
        var minimum = new Vector2(Bounds.X, Bounds.Y);
        var maximum = new Vector2(Bounds.X + Bounds.Width, Bounds.Y + Bounds.Height);
        var inside = samples.Inside(minimum, maximum) & clip;
        covered = 0;
        if (inside == 0)
        {
            return true;
        }

        var horizontalInset = new Vector2(Radii.X, 0);
        var verticalInset = new Vector2(0, Radii.Y);
        covered = (samples.Inside(minimum + horizontalInset, maximum - horizontalInset)
            | samples.Inside(minimum + verticalInset, maximum - verticalInset)) & inside;
        return covered == inside;
    }
}
