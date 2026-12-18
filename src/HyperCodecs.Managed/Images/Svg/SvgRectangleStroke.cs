// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>Computes a conservative interior that cannot meet a sharp rectangle's stroke.</summary>
internal static class SvgRectangleStroke
{
    /// <summary>Finds the region that can omit stroke strips, caps and joins.</summary>
    /// <param name="rectangle">The shape with sharp corners in user space.</param>
    /// <param name="radius">Half of the uniform stroke width.</param>
    /// <returns>The safe interior, or null when it is empty or stroke arithmetic is too close to a float limit.</returns>
    internal static SvgRectangleStrokeInteriorBox? Interior(SvgViewBox rectangle, float radius)
    {
        var origin = new Vector2(rectangle.X, rectangle.Y);
        var far = origin + new Vector2(rectangle.Width, rectangle.Height);
        var extent = far - origin;
        if (extent.X < 1 || extent.Y < 1 || !float.IsFinite(extent.LengthSquared()) || !float.IsNormal(radius * radius))
        {
            return null;
        }

        // Each axis-aligned strip has a unit normal. Allow rounding in normalization and inset endpoints.
        var margin = new Vector2(radius + radius);
        var near = origin + margin;
        var end = far - margin;
        var minimum = new Vector2(MathF.BitIncrement(near.X), MathF.BitIncrement(near.Y));
        var maximum = new Vector2(MathF.BitDecrement(end.X), MathF.BitDecrement(end.Y));
        return minimum.X < maximum.X && minimum.Y < maximum.Y ? new(minimum, maximum) : null;
    }
}
