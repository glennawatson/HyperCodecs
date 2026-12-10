// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Adds the pieces of a stroke outline, each wound clockwise on screen like <see cref="ImagePath.AddEllipse"/>, so filling them with
/// the non-zero rule unions them.
/// </summary>
internal static class StrokePieces
{
    /// <summary>Adds the rectangle a segment sweeps.</summary>
    /// <param name="result">The outline.</param>
    /// <param name="from">The start.</param>
    /// <param name="to">The end.</param>
    /// <param name="reach">Half the stroke width.</param>
    /// <param name="ends">Which ends continue past their points.</param>
    internal static void Segment(ImagePath result, Vector2 from, Vector2 to, float reach, StrokeEnds ends)
    {
        var length = Vector2.Distance(from, to);
        if (length <= 0)
        {
            return;
        }

        var along = (to - from) / length * reach;
        var across = new Vector2(-along.Y, along.X);
        var start = ends.Start ? from - along : from;
        var end = ends.End ? to + along : to;

        // Rotating a rectangle keeps its winding, so this corner order winds clockwise on screen for every direction.
        Span<Vector2> corners = [start - across, end - across, end + across, start + across];
        _ = result.AddPolygon(corners);
    }

    /// <summary>Adds the piece that fills the outside of the corner where two segments meet.</summary>
    /// <param name="result">The outline.</param>
    /// <param name="before">The start of the segment arriving at the corner.</param>
    /// <param name="corner">The corner.</param>
    /// <param name="after">The end of the segment leaving the corner.</param>
    /// <param name="reach">Half the stroke width.</param>
    /// <param name="join">How the corner is drawn.</param>
    internal static void Join(ImagePath result, Vector2 before, Vector2 corner, Vector2 after, float reach, ImageLineJoin join)
    {
        if (join == ImageLineJoin.Round)
        {
            _ = result.AddEllipse(corner, new(reach, reach));
            return;
        }

        var arriving = Normal(corner - before, reach);
        var leaving = Normal(after - corner, reach);
        var turn = Cross(corner - before, after - corner);
        if (turn == 0)
        {
            return;
        }

        // The outer side of the corner is to the left of a right turn on screen and to the right of a left turn.
        var side = turn > 0 ? -1 : 1;
        Span<Vector2> triangle = [corner, corner + (arriving * side), corner + (leaving * side)];
        if (Area(triangle) < 0)
        {
            (triangle[1], triangle[2]) = (triangle[2], triangle[1]);
        }

        _ = result.AddPolygon(triangle);
    }

    /// <summary>Gets a direction's left normal, scaled to a length.</summary>
    /// <param name="direction">The direction.</param>
    /// <param name="length">The length.</param>
    /// <returns>The normal, or zero when the direction has no length.</returns>
    private static Vector2 Normal(Vector2 direction, float length)
    {
        var size = direction.Length();
        return size <= 0 ? Vector2.Zero : new Vector2(-direction.Y, direction.X) / size * length;
    }

    /// <summary>Gets the cross product of two directions.</summary>
    /// <param name="first">The first.</param>
    /// <param name="second">The second.</param>
    /// <returns>Positive for a clockwise turn on screen.</returns>
    private static float Cross(Vector2 first, Vector2 second) => (first.X * second.Y) - (first.Y * second.X);

    /// <summary>Gets a triangle's doubled signed area, positive when it winds clockwise on screen.</summary>
    /// <param name="points">The corners.</param>
    /// <returns>The doubled area.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static float Area(ReadOnlySpan<Vector2> points) =>
        Cross(points[1] - points[0], points[2] - points[0]);
}
