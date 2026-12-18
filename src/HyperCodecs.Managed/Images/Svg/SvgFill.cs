// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>Determines silhouette coverage for both painting and geometric clipping.</summary>
internal static class SvgFill
{
    /// <summary>The minimum number of points that can enclose an area.</summary>
    private const int MinimumContourPoints = 3;

    /// <summary>Determines which sample lanes lie inside the path.</summary>
    /// <param name="contours">The contours to fill, implicitly closed for this test.</param>
    /// <param name="samples">The sample locations in local user space.</param>
    /// <param name="evenOdd">Whether to discard even winding counts.</param>
    /// <returns>The lane mask covered by the fill.</returns>
    internal static uint Coverage(List<SvgContour>? contours, SvgSamples samples, bool evenOdd)
    {
        var winding = Vector128<int>.Zero;
        foreach (var contour in CollectionsMarshal.AsSpan(contours))
        {
            var points = contour.Points;
            if (points.Count < MinimumContourPoints)
            {
                continue;
            }

            var start = points[^1];
            foreach (var end in points)
            {
                winding += Crossing(start, end, samples);
                start = end;
            }
        }

        var count = evenOdd ? winding & Vector128.Create(1) : winding;
        return ~Vector128.Equals(count, Vector128<int>.Zero).ExtractMostSignificantBits() & SvgSamples.AllLanes;
    }

    /// <summary>Counts an oriented crossing of the rightward ray in each sample lane.</summary>
    /// <param name="start">The edge's starting point.</param>
    /// <param name="end">The edge's endpoint.</param>
    /// <param name="samples">The origins of the horizontal rays.</param>
    /// <returns>The winding-count contribution of the edge in each sample lane.</returns>
    private static Vector128<int> Crossing(Vector2 start, Vector2 end, SvgSamples samples)
    {
        var rise = end.Y - start.Y;
        if (MathF.Abs(rise) <= float.Epsilon)
        {
            return Vector128<int>.Zero;
        }

        var minimum = Vector128.Create(MathF.Min(start.Y, end.Y));
        var maximum = Vector128.Create(MathF.Max(start.Y, end.Y));
        var relevant = Vector128.GreaterThanOrEqual(samples.Y, minimum) & Vector128.LessThan(samples.Y, maximum);
        var intersect = Vector128.Create(start.X) + ((samples.Y - Vector128.Create(start.Y)) * ((end.X - start.X) / rise));
        var crossing = relevant & Vector128.LessThan(samples.X, intersect);
        return crossing.AsInt32() & Vector128.Create(rise < 0 ? -1 : 1);
    }
}
