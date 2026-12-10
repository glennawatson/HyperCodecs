// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>
/// Fills a lookup from curve points with the monotone cubic of Fritsch and Carlson (1980): a cubic between each pair of points whose
/// slopes are limited so it never rises above or falls below the two points it joins.
/// </summary>
internal static class ToneCurves
{
    /// <summary>The largest squared slope ratio that keeps a segment monotone.</summary>
    private const double SlopeLimit = 9;

    /// <summary>The slope scale applied when the limit is passed.</summary>
    private const double SlopeScale = 3;

    /// <summary>The middle of a value step.</summary>
    private const double Half = 0.5;

    /// <summary>Two, for the cubic's coefficients.</summary>
    private const double Two = 2;

    /// <summary>Three, for the cubic's coefficients.</summary>
    private const double Three = 3;

    /// <summary>Fills a lookup with the curve.</summary>
    /// <param name="points">At least two points with increasing inputs.</param>
    /// <param name="lookup">The 256-value lookup.</param>
    internal static void Fill(ReadOnlySpan<ImageCurvePoint> points, Span<byte> lookup)
    {
        // Inputs are bytes that strictly increase, so there are never more than 256 points.
        Span<double> slopes = stackalloc double[ImageToneTable.Entries];
        slopes = slopes[..points.Length];
        Slopes(points, slopes);
        var first = points[0];
        var last = points[^1];
        lookup[..first.Input].Fill(first.Output);
        lookup[last.Input..].Fill(last.Output);
        for (var segment = 0; segment < points.Length - 1; segment++)
        {
            var start = points[segment];
            var end = points[segment + 1];
            double width = end.Input - start.Input;
            for (int value = start.Input; value < end.Input; value++)
            {
                var t = (value - start.Input) / width;
                var square = t * t;
                var cube = square * t;
                var y = (((Two * cube) - (Three * square) + 1) * start.Output)
                    + ((cube - (Two * square) + t) * width * slopes[segment])
                    + (((Three * square) - (Two * cube)) * end.Output)
                    + ((cube - square) * width * slopes[segment + 1]);
                lookup[value] = (byte)Math.Clamp(Math.Floor(y + Half), 0, byte.MaxValue);
            }
        }
    }

    /// <summary>Works out the slope at each point: the mean of the neighbouring secants, zero at a peak or valley, then limited per segment.</summary>
    /// <param name="points">The points.</param>
    /// <param name="slopes">The slopes, one per point.</param>
    private static void Slopes(ReadOnlySpan<ImageCurvePoint> points, Span<double> slopes)
    {
        var last = points.Length - 1;
        slopes[0] = Secant(points, 0);
        slopes[last] = Secant(points, last - 1);
        for (var point = 1; point < last; point++)
        {
            var before = Secant(points, point - 1);
            var after = Secant(points, point);
            slopes[point] = Math.Sign(before) == Math.Sign(after) && before != 0 ? (before + after) * Half : 0;
        }

        for (var segment = 0; segment < last; segment++)
        {
            Limit(slopes, segment, Secant(points, segment));
        }
    }

    /// <summary>Limits the slopes at both ends of a segment so it cannot overshoot.</summary>
    /// <param name="slopes">The slopes.</param>
    /// <param name="segment">The segment.</param>
    /// <param name="secant">The segment's secant.</param>
    private static void Limit(Span<double> slopes, int segment, double secant)
    {
        if (secant == 0)
        {
            slopes[segment] = 0;
            slopes[segment + 1] = 0;
            return;
        }

        // A slope against the segment's direction would make it turn back; flatten it.
        var a = Math.Max(0, slopes[segment] / secant);
        var b = Math.Max(0, slopes[segment + 1] / secant);
        var sum = (a * a) + (b * b);
        var scale = sum > SlopeLimit ? SlopeScale / Math.Sqrt(sum) : 1;
        slopes[segment] = scale * a * secant;
        slopes[segment + 1] = scale * b * secant;
    }

    /// <summary>Gets the slope of the straight line from one point to the next.</summary>
    /// <param name="points">The points.</param>
    /// <param name="segment">The first point.</param>
    /// <returns>The slope.</returns>
    private static double Secant(ReadOnlySpan<ImageCurvePoint> points, int segment) =>
        (points[segment + 1].Output - points[segment].Output) / (double)(points[segment + 1].Input - points[segment].Input);
}
