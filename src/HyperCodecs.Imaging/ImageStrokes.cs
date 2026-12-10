// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Turns lines into the outlines of their strokes, ready to fill with <see cref="ImageFillRule.NonZero"/>. Each segment becomes a
/// rectangle and each corner and end a circle, triangle or square, all wound the same way, so filling them together unions them
/// without seams. The outline is added to a caller's path, so drawing many strokes into one reused path allocates nothing once it
/// has grown.
/// </summary>
public static class ImageStrokes
{
    /// <summary>The offset from a segment's start to the point after its end.</summary>
    private const int PointAfterNext = 2;

    /// <summary>Half, for the stroke's reach either side of the line.</summary>
    private const float Half = 0.5F;

    /// <summary>Adds the outline of a stroke along a line through the points.</summary>
    /// <param name="points">The points, at least two to draw anything.</param>
    /// <param name="closed">Whether the line returns from the last point to the first.</param>
    /// <param name="stroke">The stroke.</param>
    /// <param name="result">The path the outline is added to.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width is not positive and finite, or the cap or join is unknown.</exception>
    public static void Outline(ReadOnlySpan<Vector2> points, bool closed, in ImageStroke stroke, ImagePath result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Check(stroke);
        if (points.Length < 2)
        {
            return;
        }

        var reach = stroke.Width * Half;
        var last = closed ? points.Length : points.Length - 1;
        for (var index = 0; index < last; index++)
        {
            var from = points[index];
            var to = points[(index + 1) % points.Length];
            StrokePieces.Segment(result, from, to, reach, ExtendsFor(stroke, closed, index, last));
            if (closed || index + 1 < last)
            {
                StrokePieces.Join(result, from, to, points[(index + PointAfterNext) % points.Length], reach, stroke.Join);
            }
        }

        if (closed || stroke.Cap != ImageLineCap.Round)
        {
            return;
        }

        _ = result.AddEllipse(points[0], new(reach, reach));
        _ = result.AddEllipse(points[^1], new(reach, reach));
    }

    /// <summary>Adds the outline of a stroke along every closed contour of a path.</summary>
    /// <param name="path">The path stroked.</param>
    /// <param name="stroke">The stroke; the cap is not used, since every contour is closed.</param>
    /// <param name="result">The path the outline is added to, which must not be <paramref name="path"/>.</param>
    /// <exception cref="ArgumentException">The two paths are the same.</exception>
    public static void Outline(ImagePath path, in ImageStroke stroke, ImagePath result)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(result);
        if (ReferenceEquals(path, result))
        {
            throw new ArgumentException("The outline must go into a different path.", nameof(result));
        }

        Check(stroke);
        var reach = stroke.Width * Half;
        var segments = path.GetSegments();
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];
            StrokePieces.Segment(result, segment.From, segment.To, reach, default);

            // Within a contour each segment starts where the one before ended, so the corner is shared with the next segment.
            var next = index + 1 < segments.Length && segments[index + 1].From == segment.To ? segments[index + 1] : FirstOfContour(segments, index);
            StrokePieces.Join(result, segment.From, segment.To, next.To, reach, stroke.Join);
        }
    }

    /// <summary>Finds the first segment of the contour that ends at a segment.</summary>
    /// <param name="segments">The segments.</param>
    /// <param name="index">The contour's last segment.</param>
    /// <returns>The contour's first segment.</returns>
    private static ImagePathSegment FirstOfContour(ReadOnlySpan<ImagePathSegment> segments, int index)
    {
        var first = index;
        while (first > 0 && segments[first - 1].To == segments[first].From)
        {
            first--;
        }

        return segments[first];
    }

    /// <summary>Gets how far a segment's ends reach past its points for square caps.</summary>
    /// <param name="stroke">The stroke.</param>
    /// <param name="closed">Whether the line is closed.</param>
    /// <param name="index">The segment.</param>
    /// <param name="last">The number of segments.</param>
    /// <returns>Whether each end is extended.</returns>
    private static StrokeEnds ExtendsFor(in ImageStroke stroke, bool closed, int index, int last) =>
        closed || stroke.Cap != ImageLineCap.Square ? default : new(index == 0, index == last - 1);

    /// <summary>Throws unless a stroke can be drawn.</summary>
    /// <param name="stroke">The stroke.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width is not positive and finite, or the cap or join is unknown.</exception>
    private static void Check(in ImageStroke stroke)
    {
        if (!float.IsFinite(stroke.Width) || stroke.Width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stroke), stroke.Width, "The stroke width must be positive and finite.");
        }

        if ((uint)stroke.Cap > (uint)ImageLineCap.Square || (uint)stroke.Join > (uint)ImageLineJoin.Bevel)
        {
            throw new ArgumentOutOfRangeException(nameof(stroke), stroke, "The cap or join is not known.");
        }
    }
}
