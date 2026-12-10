// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Works out eight angles at once. The arctangent of the smaller over the larger side comes from a minimax polynomial, accurate to
/// about 1e-5 radians, well under the 6e-3 radians between a conic gradient's table entries; the octant then sets the full angle.
/// </summary>
internal static class ConicAngles
{
    /// <summary>A quarter turn in radians.</summary>
    private const float QuarterTurn = MathF.PI * 0.5F;

    /// <summary>The polynomial's cubic coefficient.</summary>
    private const float Cubic = -0.327622764F;

    /// <summary>The polynomial's fifth-power coefficient.</summary>
    private const float Fifth = 0.15931422F;

    /// <summary>The polynomial's seventh-power coefficient.</summary>
    private const float Seventh = -0.0464964749F;

    /// <summary>Gets the angles from the positive X axis to each point, from -π to π.</summary>
    /// <param name="y">The points' Y coordinates.</param>
    /// <param name="x">The points' X coordinates.</param>
    /// <returns>The angles.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> Atan2(Vector256<float> y, Vector256<float> x)
    {
        var acrossSize = Vector256.Abs(x);
        var downSize = Vector256.Abs(y);
        var larger = Vector256.Max(acrossSize, downSize);
        var smaller = Vector256.Min(acrossSize, downSize);

        // At the centre both sides are zero; the ratio is taken as zero there, which gives the angle zero.
        var ratio = Vector256.ConditionalSelect(Vector256.Equals(larger, Vector256<float>.Zero), Vector256<float>.Zero, smaller / larger);
        var squared = ratio * ratio;
        var series = Vector256.FusedMultiplyAdd(Vector256.Create(Seventh), squared, Vector256.Create(Fifth));
        series = Vector256.FusedMultiplyAdd(series, squared, Vector256.Create(Cubic));
        var angle = Vector256.FusedMultiplyAdd(series * squared, ratio, ratio);
        angle = Vector256.ConditionalSelect(Vector256.GreaterThan(downSize, acrossSize), Vector256.Create(QuarterTurn) - angle, angle);
        angle = Vector256.ConditionalSelect(Vector256.LessThan(x, Vector256<float>.Zero), Vector256.Create(MathF.PI) - angle, angle);
        return Vector256.ConditionalSelect(Vector256.LessThan(y, Vector256<float>.Zero), -angle, angle);
    }
}
