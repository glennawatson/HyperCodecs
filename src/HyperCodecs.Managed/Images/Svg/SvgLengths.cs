// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Resolves SVG lengths in viewport user units.</summary>
internal static class SvgLengths
{
    /// <summary>The CSS reference dots per inch.</summary>
    private const float PixelsPerInch = 96;

    /// <summary>The number of hundredths in a unit value.</summary>
    private const float Percent = 100;

    /// <summary>The centimeter equivalent of an inch.</summary>
    private const float CentimetersPerInch = 2.54F;

    /// <summary>The millimeter equivalent of an inch.</summary>
    private const float MillimetersPerInch = 25.4F;

    /// <summary>The point equivalent of an inch.</summary>
    private const float PointsPerInch = 72;

    /// <summary>The pica equivalent of an inch.</summary>
    private const float PicasPerInch = 6;

    /// <summary>The number of quarter millimeters in one millimeter.</summary>
    private const float QuarterMillimetersPerMillimeter = 4;

    /// <summary>Gets the length, falling back on missing or unsupported values.</summary>
    /// <param name="value">The number and optional CSS unit.</param>
    /// <param name="relative">The extent corresponding to 100 percent.</param>
    /// <param name="fallback">The value used for missing or invalid lengths.</param>
    /// <returns>The resolved length in user units.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float Read(ReadOnlySpan<char> value, float relative, float fallback) => Resolve(Parse(value), relative, fallback);

    /// <summary>Parses a length without resolving a percentage, for values found before their reference box is known.</summary>
    /// <param name="value">The number and optional CSS unit.</param>
    /// <returns>The parsed length; its number is NaN when the text is not a number.</returns>
    internal static SvgPendingLength Parse(ReadOnlySpan<char> value)
    {
        value = value.Trim();
        var length = SvgNumbers.NumberLength(value);
        if (!float.TryParse(value[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return new(float.NaN, float.NaN, false);
        }

        var unit = value[length..];
        return unit.SequenceEqual("%") ? new(number, float.NaN, true) : new(number, Unit(unit), false);
    }

    /// <summary>Resolves a parsed length, falling back on a missing or unusable one.</summary>
    /// <param name="length">The parsed length, or null when none was given.</param>
    /// <param name="relative">The extent corresponding to 100 percent.</param>
    /// <param name="fallback">The value used for missing or invalid lengths.</param>
    /// <returns>The length in user units.</returns>
    internal static float Resolve(SvgPendingLength? length, float relative, float fallback) =>
        length is { } value ? Resolve(value, relative, fallback) : fallback;

    /// <summary>Resolves a parsed length, falling back on an unusable one.</summary>
    /// <param name="length">The parsed length.</param>
    /// <param name="relative">The extent corresponding to 100 percent.</param>
    /// <param name="fallback">The value used for invalid lengths.</param>
    /// <returns>The length in user units.</returns>
    internal static float Resolve(SvgPendingLength length, float relative, float fallback)
    {
        var pixels = length.Number * (length.Percent ? relative / Percent : length.Scale);
        return float.IsFinite(pixels) ? pixels : fallback;
    }

    /// <summary>Maps CSS absolute units into user units.</summary>
    /// <param name="unit">The length unit after the number, other than a percentage.</param>
    /// <returns>The unit scale, or NaN when the unit is unknown.</returns>
    private static float Unit(ReadOnlySpan<char> unit) => unit.IsEmpty || unit.SequenceEqual("px") ? 1 : AbsoluteUnit(unit);

    /// <summary>Maps the physical CSS units into pixels.</summary>
    /// <param name="unit">The length unit after the number.</param>
    /// <returns>The unit scale, or NaN when the unit is unknown.</returns>
    private static float AbsoluteUnit(ReadOnlySpan<char> unit)
    {
        if (unit.SequenceEqual("in"))
        {
            return PixelsPerInch;
        }

        if (unit.SequenceEqual("cm"))
        {
            return PixelsPerInch / CentimetersPerInch;
        }

        if (unit.SequenceEqual("mm"))
        {
            return PixelsPerInch / MillimetersPerInch;
        }

        if (unit.SequenceEqual("Q") || unit.SequenceEqual("q"))
        {
            return PixelsPerInch / MillimetersPerInch / QuarterMillimetersPerMillimeter;
        }

        if (unit.SequenceEqual("pt"))
        {
            return PixelsPerInch / PointsPerInch;
        }

        return unit.SequenceEqual("pc") ? PixelsPerInch / PicasPerInch : float.NaN;
    }
}
