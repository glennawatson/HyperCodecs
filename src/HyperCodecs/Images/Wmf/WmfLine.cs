// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Clips and rasterizes single-pixel WMF pen strokes.</summary>
internal static class WmfLine
{
    /// <summary>The denominator used to compute a half-step raster bias.</summary>
    private const int RoundDivisor = 2;

    /// <summary>Draws the clipped portion of a segment, excluding the original final endpoint.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="clip">The device clipping rectangle.</param>
    /// <param name="start">The first endpoint in raster coordinates.</param>
    /// <param name="end">The last endpoint in raster coordinates.</param>
    /// <param name="color">The opaque pen color, or transparent for a null pen.</param>
    internal static void Draw(scoped ref WmfCanvas canvas, WmfBounds clip, WmfPoint start, WmfPoint end, uint color)
    {
        if (color == 0 || clip.IsEmpty || start == end)
        {
            return;
        }

        if (start.Y == end.Y)
        {
            Horizontal(ref canvas, clip, start, end, color);
            return;
        }

        if (Math.Abs(end.X - start.X) >= Math.Abs(end.Y - start.Y))
        {
            Plot(ref canvas, clip, start, end, color, transpose: false);
        }
        else
        {
            Plot(ref canvas, new(clip.Top, clip.Left, clip.Bottom, clip.Right), new(start.Y, start.X), new(end.Y, end.X), color, transpose: true);
        }
    }

    /// <summary>Writes a horizontal segment using the same bulk fill as shape interiors.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="clip">The device clipping rectangle.</param>
    /// <param name="start">The first endpoint in raster coordinates.</param>
    /// <param name="end">The last endpoint in raster coordinates.</param>
    /// <param name="color">The opaque pen color.</param>
    private static void Horizontal(scoped ref WmfCanvas canvas, WmfBounds clip, WmfPoint start, WmfPoint end, uint color)
    {
        if (start.Y < clip.Top || start.Y >= clip.Bottom)
        {
            return;
        }

        var offset = start.X > end.X ? 1 : 0;
        var left = Math.Max(clip.Left, Math.Min(start.X, end.X) + offset);
        var right = Math.Min(clip.Right, Math.Max(start.X, end.X) + offset);
        canvas.Fill(left, right, start.Y, color);
    }

    /// <summary>Clips the major axis without rounding the endpoints before rasterization.</summary>
    /// <param name="canvas">The raster and work budget.</param>
    /// <param name="clip">The device clipping rectangle, transposed for a Y-major segment.</param>
    /// <param name="start">The first endpoint in major-axis order.</param>
    /// <param name="end">The last endpoint in major-axis order.</param>
    /// <param name="color">The opaque pen color.</param>
    /// <param name="transpose">Whether the major axis corresponds to raster rows.</param>
    private static void Plot(scoped ref WmfCanvas canvas, WmfBounds clip, WmfPoint start, WmfPoint end, uint color, bool transpose)
    {
        var offset = start.X > end.X ? 1 : 0;
        var left = Math.Max(clip.Left, Math.Min(start.X, end.X) + offset);
        var right = Math.Min(clip.Right, Math.Max(start.X, end.X) + offset);
        if (left >= right || Math.Min(start.Y, end.Y) >= clip.Bottom || Math.Max(start.Y, end.Y) < clip.Top)
        {
            return;
        }

        canvas.Spend(right - left);
        var majorLength = Math.Abs(end.X - start.X);
        var minorDelta = end.Y - start.Y;
        var minorLength = Math.Abs(minorDelta);
        var minorDirection = Math.Sign(minorDelta);
        var initialBias = (majorLength - 1) / RoundDivisor;
        for (var major = left; major < right; major++)
        {
            canvas.Spend(0);

            // Measure from the original endpoint so clipping does not change the rasterized slope or tie breaks.
            var numerator = ((long)Math.Abs(major - start.X) * minorLength) + initialBias;
            var minor = start.Y + (minorDirection * (int)(numerator / majorLength));
            if (minor >= clip.Top && minor < clip.Bottom)
            {
                canvas.SetPixel(transpose ? minor : major, transpose ? major : minor, color);
            }
        }
    }
}
