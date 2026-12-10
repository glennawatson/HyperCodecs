// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Works out a vignette's amount for each pixel of a row: 255 inside the inner circle, falling along a smooth step to 255 less the
/// strength at the outer circle and beyond. Eight pixels go at a time.
/// </summary>
internal static class VignetteRows
{
    /// <summary>Half a pixel, for pixel centres and rounding.</summary>
    private const float Half = 0.5F;

    /// <summary>The smooth step's cubic term's coefficient.</summary>
    private const float StepCubic = 2;

    /// <summary>The smooth step's square term's coefficient.</summary>
    private const float StepSquare = 3;

    /// <summary>The largest amount.</summary>
    private const float Full = byte.MaxValue;

    /// <summary>Works out a vignette's values for an image.</summary>
    /// <param name="size">The image size.</param>
    /// <param name="vignette">The vignette.</param>
    /// <returns>The values.</returns>
    internal static VignetteShape Prepare(ImageSize size, in ImageVignette vignette)
    {
        var centreX = size.Width * Half;
        var centreY = size.Height * Half;
        var corner = MathF.Sqrt((centreX * centreX) + (centreY * centreY));
        var ramp = vignette.Outer - vignette.Inner;

        // With no ramp the edge is hard: the largest finite slope turns any distance past the inner circle into a full step.
        var inverseRamp = ramp > 0 ? MathF.Min(1 / ramp, float.MaxValue) : float.MaxValue;
        return new(centreX, centreY, 1 / corner, vignette.Inner, inverseRamp, vignette.Strength * Full);
    }

    /// <summary>Writes one row's amounts.</summary>
    /// <param name="shape">The vignette's values.</param>
    /// <param name="row">The row.</param>
    /// <param name="amounts">Each pixel's amount.</param>
    /// <returns>Whether any pixel changes; a row wholly inside the inner circle does not, and is not written.</returns>
    internal static bool Write(in VignetteShape shape, int row, Span<byte> amounts)
    {
        var down = (row + Half - shape.CentreY) * shape.InverseCorner;
        var farthest = shape.CentreX * shape.InverseCorner;
        if (shape.Strength <= 0 || MathF.Sqrt((farthest * farthest) + (down * down)) <= shape.Inner)
        {
            return false;
        }

        var downSquared = down * down;
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; index <= amounts.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var at = index;
                var first = Lanes(shape, at, downSquared);
                at += Vector256<int>.Count;
                var second = Lanes(shape, at, downSquared);
                at += Vector256<int>.Count;
                var third = Lanes(shape, at, downSquared);
                at += Vector256<int>.Count;
                var fourth = Lanes(shape, at, downSquared);
                var low = Vector256.Narrow(first, second);
                var high = Vector256.Narrow(third, fourth);
                Vector256.Narrow(low.AsUInt16(), high.AsUInt16()).CopyTo(amounts[index..]);
            }
        }

        for (; index < amounts.Length; index++)
        {
            var across = (index + Half - shape.CentreX) * shape.InverseCorner;
            amounts[index] = (byte)Amount(shape, MathF.Sqrt((across * across) + downSquared));
        }

        return true;
    }

    /// <summary>Works out eight pixels' amounts.</summary>
    /// <param name="shape">The vignette's values.</param>
    /// <param name="first">The first pixel's column.</param>
    /// <param name="downSquared">The row's squared distance from the centre, in corner distances.</param>
    /// <returns>The amounts, each from 0 to 255.</returns>
    private static Vector256<int> Lanes(in VignetteShape shape, int first, float downSquared)
    {
        var across = (Vector256.Create(first + Half - shape.CentreX) + Vector256<float>.Indices) * Vector256.Create(shape.InverseCorner);
        var distance = Vector256.Sqrt(Vector256.FusedMultiplyAdd(across, across, Vector256.Create(downSquared)));
        var t = Vector256.Min(Vector256.Max((distance - Vector256.Create(shape.Inner)) * Vector256.Create(shape.InverseRamp), Vector256<float>.Zero), Vector256<float>.One);
        var step = t * t * (Vector256.Create(StepSquare) - (Vector256.Create(StepCubic) * t));
        return Vector256.ConvertToInt32(Vector256.Create(Full + Half) - (step * Vector256.Create(shape.Strength)));
    }

    /// <summary>Works out one pixel's amount.</summary>
    /// <param name="shape">The vignette's values.</param>
    /// <param name="distance">The pixel's distance from the centre, in corner distances.</param>
    /// <returns>The amount, from 0 to 255.</returns>
    private static int Amount(in VignetteShape shape, float distance)
    {
        var t = Math.Clamp((distance - shape.Inner) * shape.InverseRamp, 0, 1);
        return (int)(Full + Half - (t * t * (StepSquare - (StepCubic * t)) * shape.Strength));
    }
}
