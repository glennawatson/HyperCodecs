// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Imaging;

/// <summary>Builds tone tables for levels, gamma, curves, thresholds, posterising and inverting, each applied to every channel on its own.</summary>
public static class ImageTones
{
    /// <summary>The largest channel value.</summary>
    private const double ChannelMax = byte.MaxValue;

    /// <summary>Added before truncating so values round to nearest.</summary>
    private const double Half = 0.5;

    /// <summary>The fewest levels posterising may keep.</summary>
    private const int FewestLevels = 2;

    /// <summary>Gets a table that maps each value to itself.</summary>
    public static ImageToneTable Identity { get; } = Build(static value => value);

    /// <summary>Gets a table that turns each value into its opposite.</summary>
    public static ImageToneTable Invert { get; } = Build(static value => byte.MaxValue - value);

    /// <summary>Makes a levels table: values at or below the black point become the output black, at or above the white point the output white, and the rest follow a gamma curve between.</summary>
    /// <param name="inputBlack">The value that becomes the output black.</param>
    /// <param name="inputWhite">The value that becomes the output white; greater than the black point.</param>
    /// <param name="gamma">The midtone gamma; above 1 lightens, below 1 darkens.</param>
    /// <param name="outputBlack">The darkest value out.</param>
    /// <param name="outputWhite">The lightest value out.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The white point is not above the black point, or the gamma is not positive and finite.</exception>
    public static ImageToneTable Levels(byte inputBlack, byte inputWhite, double gamma, byte outputBlack, byte outputWhite)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(inputWhite, inputBlack);
        CheckGamma(gamma);
        var range = inputWhite - inputBlack;
        var spread = outputWhite - outputBlack;
        var power = 1 / gamma;
        return Build(value =>
        {
            var position = Math.Clamp((value - inputBlack) / (double)range, 0, 1);
            return (int)Math.Floor(outputBlack + (spread * Math.Pow(position, power)) + Half);
        });
    }

    /// <summary>Makes a gamma table; above 1 lightens the midtones, below 1 darkens them.</summary>
    /// <param name="gamma">The gamma.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The gamma is not positive and finite.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageToneTable Gamma(double gamma) => Levels(0, byte.MaxValue, gamma, 0, byte.MaxValue);

    /// <summary>Makes a threshold table: values at or above the level become 255, the rest 0.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageToneTable Threshold(byte level) => Build(value => value >= level ? byte.MaxValue : 0);

    /// <summary>Makes a posterising table that keeps a number of evenly spaced levels, each value going to the nearest.</summary>
    /// <param name="levels">The levels kept, from 2 to 256.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The levels are outside 2 to 256.</exception>
    public static ImageToneTable Posterize(int levels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(levels, FewestLevels);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(levels, ImageToneTable.Entries);
        var steps = levels - 1;
        return Build(value => (int)Math.Floor((Math.Floor((value * steps / ChannelMax) + Half) * ChannelMax / steps) + Half));
    }

    /// <summary>
    /// Makes a smooth curve through points, which never overshoots between them, so values between two points stay between their
    /// outputs. Values before the first point or after the last take that point's output.
    /// </summary>
    /// <param name="points">The points, at least two, with inputs in increasing order.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">There are fewer than two points, or the inputs do not increase.</exception>
    public static ImageToneTable Curve(ReadOnlySpan<ImageCurvePoint> points)
    {
        if (points.Length < FewestLevels)
        {
            throw new ArgumentException("A curve needs at least two points.", nameof(points));
        }

        for (var point = 1; point < points.Length; point++)
        {
            if (points[point].Input <= points[point - 1].Input)
            {
                throw new ArgumentException("The inputs must increase.", nameof(points));
            }
        }

        Span<byte> lookup = stackalloc byte[ImageToneTable.Entries];
        ToneCurves.Fill(points, lookup);
        return ImageToneTable.Create(lookup);
    }

    /// <summary>
    /// Makes a table that stretches each channel so the darkest and lightest values in a histogram, ignoring a fraction of outliers at
    /// each end, become 0 and 255.
    /// </summary>
    /// <param name="histogram">The histogram of the image.</param>
    /// <param name="clip">The fraction of pixels at each end to ignore, from 0 to under 0.5.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fraction is outside 0 to 0.5.</exception>
    public static ImageToneTable AutoLevels(ImageHistogram histogram, double clip)
    {
        ArgumentNullException.ThrowIfNull(histogram);
        ArgumentOutOfRangeException.ThrowIfLessThan(clip, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(clip, Half);
        Span<byte> red = stackalloc byte[ImageToneTable.Entries];
        Span<byte> green = stackalloc byte[ImageToneTable.Entries];
        Span<byte> blue = stackalloc byte[ImageToneTable.Entries];
        Stretch(histogram.Red, clip, red);
        Stretch(histogram.Green, clip, green);
        Stretch(histogram.Blue, clip, blue);
        return ImageToneTable.Create(red, green, blue);
    }

    /// <summary>Throws unless a gamma is positive and finite.</summary>
    /// <param name="gamma">The gamma.</param>
    /// <exception cref="ArgumentOutOfRangeException">The gamma is not positive and finite.</exception>
    private static void CheckGamma(double gamma)
    {
        if (!double.IsFinite(gamma) || gamma <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(gamma), gamma, "The gamma must be positive and finite.");
        }
    }

    /// <summary>Fills one channel's stretch from its counts.</summary>
    /// <param name="counts">The channel's counts.</param>
    /// <param name="clip">The fraction ignored at each end.</param>
    /// <param name="lookup">The lookup to fill.</param>
    private static void Stretch(ReadOnlySpan<long> counts, double clip, Span<byte> lookup)
    {
        var low = ImageHistogram.Percentile(counts, clip);
        var high = ImageHistogram.Percentile(counts, 1 - clip);
        if (high <= low)
        {
            Identity.Red.CopyTo(lookup);
            return;
        }

        var range = (double)(high - low);
        for (var value = 0; value < lookup.Length; value++)
        {
            lookup[value] = (byte)Math.Floor((Math.Clamp((value - low) / range, 0, 1) * ChannelMax) + Half);
        }
    }

    /// <summary>Builds a table from a function of the value, clamping each result to a byte.</summary>
    /// <param name="map">The function.</param>
    /// <returns>The table.</returns>
    private static ImageToneTable Build(Func<int, int> map)
    {
        Span<byte> lookup = stackalloc byte[ImageToneTable.Entries];
        for (var value = 0; value < lookup.Length; value++)
        {
            lookup[value] = (byte)Math.Clamp(map(value), 0, byte.MaxValue);
        }

        return ImageToneTable.Create(lookup);
    }
}
