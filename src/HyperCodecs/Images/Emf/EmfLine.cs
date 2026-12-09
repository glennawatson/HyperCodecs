// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>Clips and rasterizes cosmetic pen strokes.</summary>
internal static class EmfLine
{
    /// <summary>Draws a one-pixel-wide line, excluding the recorded final endpoint.</summary>
    /// <param name="pixels">The packed output pixels.</param>
    /// <param name="width">The pixel stride.</param>
    /// <param name="pixel">The packed pen color.</param>
    /// <param name="clip">The exclusive clipping rectangle.</param>
    /// <param name="start">The first device coordinate.</param>
    /// <param name="end">The final device coordinate.</param>
    /// <param name="token">Cancels drawing.</param>
    internal static void Draw(Span<uint> pixels, int width, uint pixel, EmfRectangle clip, EmfPoint start, EmfPoint end, CancellationToken token)
    {
        if (!Clip(clip, start, end, out var first, out var last))
        {
            return;
        }

        var x = Coordinate(first.X, clip.Left, clip.Right);
        var y = Coordinate(first.Y, clip.Top, clip.Bottom);
        var endX = Coordinate(last.X, clip.Left, clip.Right);
        var endY = Coordinate(last.Y, clip.Top, clip.Bottom);
        Rasterize(pixels, width, pixel, new(x, y, endX, endY), last == end, token);
    }

    /// <summary>Clips a segment before rounding to avoid walking off-screen coordinates.</summary>
    /// <param name="clip">The exclusive clipping rectangle.</param>
    /// <param name="start">The recorded first endpoint.</param>
    /// <param name="end">The recorded last endpoint.</param>
    /// <param name="first">The first visible point.</param>
    /// <param name="last">The last visible point.</param>
    /// <returns>Whether any of the segment is visible.</returns>
    private static bool Clip(EmfRectangle clip, EmfPoint start, EmfPoint end, out EmfPoint first, out EmfPoint last)
    {
        first = start;
        last = end;
        if (clip.Left >= clip.Right || clip.Top >= clip.Bottom)
        {
            return false;
        }

        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;
        double from = 0;
        double until = 1;
        if (!ClipEdge(-deltaX, start.X - clip.Left, ref from, ref until)
            || !ClipEdge(deltaX, clip.Right - 1 - start.X, ref from, ref until)
            || !ClipEdge(-deltaY, start.Y - clip.Top, ref from, ref until)
            || !ClipEdge(deltaY, clip.Bottom - 1 - start.Y, ref from, ref until))
        {
            return false;
        }

        first = new(start.X + (from * deltaX), start.Y + (from * deltaY));
        last = until is 1 ? end : new(start.X + (until * deltaX), start.Y + (until * deltaY));
        return true;
    }

    /// <summary>Restricts the segment parameter interval to the inside of one clip edge.</summary>
    /// <param name="direction">The signed change in distance.</param>
    /// <param name="distance">The signed starting distance from the edge.</param>
    /// <param name="from">The earliest visible segment parameter.</param>
    /// <param name="until">The latest visible segment parameter.</param>
    /// <returns>Whether the interval remains nonempty.</returns>
    private static bool ClipEdge(double direction, double distance, ref double from, ref double until)
    {
        if (direction is 0)
        {
            return distance >= 0;
        }

        var intersection = distance / direction;
        if (direction < 0)
        {
            from = Math.Max(from, intersection);
        }
        else
        {
            until = Math.Min(until, intersection);
        }

        return from <= until;
    }

    /// <summary>Rounds a clipped coordinate to a visible integer position.</summary>
    /// <param name="value">The coordinate before rounding.</param>
    /// <param name="first">The first visible position.</param>
    /// <param name="limit">The exclusive limit.</param>
    /// <returns>The clipped integer coordinate.</returns>
    private static int Coordinate(double value, int first, int limit) =>
        (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), first, limit - 1);

    /// <summary>Steps through the visible integer pixels of a clipped segment.</summary>
    /// <param name="pixels">The output buffer.</param>
    /// <param name="width">The pixel stride.</param>
    /// <param name="pixel">The pen color.</param>
    /// <param name="endpoints">The clipped start and end points in rectangle order.</param>
    /// <param name="excludeFinal">Whether the visible end is the original endpoint.</param>
    /// <param name="token">Cancels drawing.</param>
    private static void Rasterize(Span<uint> pixels, int width, uint pixel, EmfRectangle endpoints, bool excludeFinal, CancellationToken token)
    {
        var (x, y, endX, endY) = endpoints;
        var deltaX = Math.Abs(endX - x);
        var deltaY = -Math.Abs(endY - y);
        var stepX = x < endX ? 1 : -1;
        var stepY = y < endY ? 1 : -1;
        var error = deltaX + deltaY;
        while (x != endX || y != endY)
        {
            token.ThrowIfCancellationRequested();
            pixels[(y * width) + x] = pixel;
            var doubled = error + error;
            if (doubled >= deltaY)
            {
                error += deltaY;
                x += stepX;
            }

            if (doubled > deltaX)
            {
                continue;
            }

            error += deltaX;
            y += stepY;
        }

        if (excludeFinal)
        {
            return;
        }

        pixels[(endY * width) + endX] = pixel;
    }
}
