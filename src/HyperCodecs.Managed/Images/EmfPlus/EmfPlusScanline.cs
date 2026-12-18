// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Tests and paints covered pixels in a clipped affine scanline.</summary>
internal static class EmfPlusScanline
{
    /// <summary>The width of a four-lane coverage batch.</summary>
    private const int Lanes = 4;

    /// <summary>The factor that converts a normalized distance across a diameter to a radius.</summary>
    private const float DiameterFactor = 2;

    /// <summary>The horizontal offset of the third lane in the coverage batch.</summary>
    private const int ThirdLaneOffset = 2;

    /// <summary>The horizontal offset of the fourth lane in the coverage batch.</summary>
    private const int FourthLaneOffset = 3;

    /// <summary>The column offsets for four neighboring output pixels.</summary>
    private static readonly Vector128<int> ColumnOffsets = Vector128.Create(0, 1, ThirdLaneOffset, FourthLaneOffset);

    /// <summary>Paints one row with SIMD coverage testing and a scalar fallback.</summary>
    /// <param name="row">The candidate range of output pixels in this row.</param>
    /// <param name="left">The first candidate output column.</param>
    /// <param name="y">The output row coordinate.</param>
    /// <param name="rectangle">The shape bounds in world space.</param>
    /// <param name="transform">The transform from output pixels to world space.</param>
    /// <param name="paint">The shape type, fill color, and compositing mode.</param>
    internal static void Paint(Span<uint> row, int left, int y, EmfPlusRectangle rectangle, Matrix3x2 transform, EmfPlusPaint paint)
    {
        var x = 0;
        var verticalCenter = y + EmfPlusSurface.PixelCenter;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; x <= row.Length - Lanes; x += Lanes)
            {
                var mask = CoveredLanes(left + x, verticalCenter, rectangle, transform, paint.Ellipse);
                while (mask != 0)
                {
                    var lane = BitOperations.TrailingZeroCount(mask);
                    var index = x + lane;
                    row[index] = paint.Apply(row[index]);
                    mask &= mask - 1;
                }
            }
        }

        for (; x < row.Length; x++)
        {
            var horizontalCenter = (left + x) + EmfPlusSurface.PixelCenter;
            var worldX = ((horizontalCenter * transform.M11) + (verticalCenter * transform.M21)) + transform.M31;
            var worldY = ((horizontalCenter * transform.M12) + (verticalCenter * transform.M22)) + transform.M32;
            var covered = paint.Ellipse ? rectangle.ContainsInEllipse(worldX, worldY) : rectangle.Contains(worldX, worldY);
            if (covered)
            {
                row[x] = paint.Apply(row[x]);
            }
        }
    }

    /// <summary>Returns one bit for each of four neighboring pixels covered by the shape.</summary>
    /// <param name="x">The first pixel column.</param>
    /// <param name="y">The shared vertical pixel center.</param>
    /// <param name="rectangle">The shape bounds in world space.</param>
    /// <param name="transform">The transform from output pixels to world space.</param>
    /// <param name="ellipse">Whether the shape is the ellipse within the rectangle.</param>
    /// <returns>The covered lane bitmask.</returns>
    private static uint CoveredLanes(int x, float y, EmfPlusRectangle rectangle, Matrix3x2 transform, bool ellipse)
    {
        var centers = Vector128.ConvertToSingle(Vector128.Create(x) + ColumnOffsets) + Vector128.Create(EmfPlusSurface.PixelCenter);
        var worldX = ((centers * transform.M11) + Vector128.Create(y * transform.M21)) + Vector128.Create(transform.M31);
        var worldY = ((centers * transform.M12) + Vector128.Create(y * transform.M22)) + Vector128.Create(transform.M32);
        if (ellipse)
        {
            var horizontal = (DiameterFactor * ((worldX - Vector128.Create(rectangle.Left)) / Vector128.Create(rectangle.Right - rectangle.Left))) - Vector128<float>.One;
            var vertical = (DiameterFactor * ((worldY - Vector128.Create(rectangle.Top)) / Vector128.Create(rectangle.Bottom - rectangle.Top))) - Vector128<float>.One;
            return Vector128.LessThanOrEqual((horizontal * horizontal) + (vertical * vertical), Vector128<float>.One).ExtractMostSignificantBits();
        }

        var horizontalMask = Vector128.GreaterThanOrEqual(worldX, Vector128.Create(rectangle.Left))
            & Vector128.LessThan(worldX, Vector128.Create(rectangle.Right));
        var verticalMask = Vector128.GreaterThanOrEqual(worldY, Vector128.Create(rectangle.Top))
            & Vector128.LessThan(worldY, Vector128.Create(rectangle.Bottom));
        return (horizontalMask & verticalMask).ExtractMostSignificantBits();
    }
}
