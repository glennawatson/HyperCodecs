// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>A resolved SVG paint server in a graphic's local coordinates.</summary>
/// <param name="Stops">The colour stops in nondecreasing offset order.</param>
/// <param name="Area">The gradient's axis or focal and outer circles.</param>
/// <param name="Inverse">The map from shape coordinates into gradient coordinates.</param>
/// <param name="Spread">The handling of offsets outside the unit interval.</param>
internal sealed record SvgGradientPaint(
    List<SvgGradientStop> Stops,
    SvgGradientArea Area,
    Matrix3x2 Inverse,
    SvgGradientSpread Spread)
{
    /// <summary>The period of a reflected gradient before the same stop order repeats.</summary>
    private const float ReflectPeriod = 2;

    /// <summary>The product coefficient in the quadratic discriminant.</summary>
    private const float DiscriminantFactor = 4;

    /// <summary>The coefficient of the radial quadratic denominator.</summary>
    private const float QuadraticFactor = 2;

    /// <summary>Samples straight sRGB and opacity between the surrounding stops.</summary>
    /// <param name="local">The point in the graphic's user coordinates.</param>
    /// <returns>The interpolated colour and alpha.</returns>
    internal SvgColor Sample(Vector2 local)
    {
        if (Stops.Count == 0)
        {
            return default;
        }

        var point = Vector2.Transform(local, Inverse) - Area.Start;
        var position = Area.Radial ? RadialPosition(point) : LinearPosition(point);
        return AtOffset(Wrap(position));
    }

    /// <summary>Interpolates colour and opacity independently on the sRGB axis.</summary>
    /// <param name="before">The preceding colour stop.</param>
    /// <param name="after">The following colour stop.</param>
    /// <param name="offset">The normalized sample position.</param>
    /// <returns>The interpolated colour and alpha.</returns>
    private static SvgColor Interpolate(SvgGradientStop before, SvgGradientStop after, float offset)
    {
        if (offset < before.Offset)
        {
            return before.Color;
        }

        var fraction = (offset - before.Offset) / (after.Offset - before.Offset);
        var left = before.Color;
        var right = after.Color;
        return new(
            Mix(left.Red, right.Red, fraction),
            Mix(left.Green, right.Green, fraction),
            Mix(left.Blue, right.Blue, fraction),
            Mix(left.Alpha, right.Alpha, fraction));
    }

    /// <summary>Rounds an interpolated unit colour component to a byte.</summary>
    /// <param name="left">The preceding channel value.</param>
    /// <param name="right">The following channel value.</param>
    /// <param name="fraction">The fraction between the two stops.</param>
    /// <returns>The channel at that fraction.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Mix(byte left, byte right, float fraction) =>
        SvgColor.ToByte(left + ((right - left) * fraction));

    /// <summary>Projects the sample on the linear gradient axis.</summary>
    /// <param name="point">The displacement from the gradient's origin.</param>
    /// <returns>The unbounded gradient position.</returns>
    private float LinearPosition(Vector2 point)
    {
        var extent = Area.Delta.LengthSquared();
        return extent == 0 ? 1 : Vector2.Dot(point, Area.Delta) / extent;
    }

    /// <summary>Finds the outermost interpolated circle containing the sample.</summary>
    /// <param name="point">The displacement from the focal centre.</param>
    /// <returns>The interpolating circle's unbounded position.</returns>
    private float RadialPosition(Vector2 point)
    {
        var growth = Area.RadiusGrowth;
        var radius = Area.Radius;
        var squaredCoefficient = Area.Delta.LengthSquared() - (growth * growth);
        var linearCoefficient = -QuadraticFactor * (Vector2.Dot(point, Area.Delta) + (radius * growth));
        var constantTerm = point.LengthSquared() - (radius * radius);
        if (squaredCoefficient == 0)
        {
            return linearCoefficient == 0 ? 1 : -constantTerm / linearCoefficient;
        }

        var discriminant = (linearCoefficient * linearCoefficient) - (DiscriminantFactor * squaredCoefficient * constantTerm);
        return (-linearCoefficient - MathF.Sqrt(MathF.Max(0, discriminant))) / (QuadraticFactor * squaredCoefficient);
    }

    /// <summary>Maps a sample to the repeating, reflecting or padded interval.</summary>
    /// <param name="offset">The unbounded gradient position.</param>
    /// <returns>The position after applying the spread method.</returns>
    private float Wrap(float offset) =>
        !float.IsFinite(offset) ? 1 : Spread switch
        {
            SvgGradientSpread.Repeat => offset - MathF.Floor(offset),
            SvgGradientSpread.Reflect => 1 - MathF.Abs(1 - (offset - (ReflectPeriod * MathF.Floor(offset / ReflectPeriod)))),
            _ => Math.Clamp(offset, 0, 1),
        };

    /// <summary>Finds neighboring stops, giving a shared offset to its last stop.</summary>
    /// <param name="offset">The position in the gradient's unit interval.</param>
    /// <returns>The colour at the position.</returns>
    private SvgColor AtOffset(float offset)
    {
        var before = Stops[0];
        for (var i = 1; i < Stops.Count; i++)
        {
            var after = Stops[i];
            if (offset < after.Offset)
            {
                return Interpolate(before, after, offset);
            }

            before = after;
        }

        return before.Color;
    }
}
