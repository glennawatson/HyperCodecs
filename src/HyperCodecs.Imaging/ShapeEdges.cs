// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>Turns path segments into rasteriser edges, ordered top to bottom with their winding direction, and sorts them by top.</summary>
internal static class ShapeEdges
{
    /// <summary>Prepares every segment and sorts the edges by their top.</summary>
    /// <param name="segments">The segments.</param>
    /// <param name="transform">The transform applied to each point.</param>
    /// <param name="edges">The edges written, one per segment at most.</param>
    /// <returns>The edges written.</returns>
    internal static int Prepare(ReadOnlySpan<ImagePathSegment> segments, Matrix3x2 transform, Span<ShapeEdge> edges)
    {
        var count = 0;
        foreach (var segment in segments)
        {
            var from = Vector2.Transform(segment.From, transform);
            var to = Vector2.Transform(segment.To, transform);
            var rise = to.Y - from.Y;
            var slope = (to.X - from.X) / rise;

            // An edge so nearly flat that its slope overflows encloses no measurable area, and its infinite slope would make the row sums NaN.
            if (!float.IsFinite(from.X + from.Y + to.X + to.Y) || !float.IsFinite(slope))
            {
                continue;
            }

            edges[count] = rise > 0 ? new(from.Y, to.Y, from.X, slope, 1) : new(to.Y, from.Y, to.X, slope, -1);
            count++;
        }

        edges[..count].Sort(static (left, right) => left.Top.CompareTo(right.Top));
        return count;
    }
}
