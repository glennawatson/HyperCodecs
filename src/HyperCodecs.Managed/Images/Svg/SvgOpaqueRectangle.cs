// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>Writes whole rows when the opaque rectangle covers every sample in its pixel bounds.</summary>
internal static class SvgOpaqueRectangle
{
    /// <summary>Fills the viewport intersection of a solid, unstroked rectangle if every sample is covered.</summary>
    /// <param name="surface">The destination raster.</param>
    /// <param name="bounds">The conservative device bounds.</param>
    /// <param name="rectangle">The shape in local coordinates.</param>
    /// <param name="color">The opaque, fully visible fill.</param>
    /// <param name="inverse">The axis-aligned device-to-local map.</param>
    /// <returns>True if the rows were written.</returns>
    internal static bool TryFill(SvgSurface surface, SvgRasterSvgBounds bounds, SvgViewBox rectangle, SvgColor color, Matrix3x2 inverse)
    {
        var width = bounds.Right - bounds.Left;
        if (width < Vector128<uint>.Count || bounds.Top >= bounds.Bottom || !CoversBounds(bounds, rectangle, inverse))
        {
            return false;
        }

        Span<byte> redGreenBlueAlpha = [color.Red, color.Green, color.Blue, byte.MaxValue];
        var packed = MemoryMarshal.Read<uint>(redGreenBlueAlpha);
        var pixels = MemoryMarshal.Cast<byte, uint>(surface.Pixels);
        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            surface.CancellationToken.ThrowIfCancellationRequested();
            pixels.Slice((y * surface.Size.Width) + bounds.Left, width).Fill(packed);
        }

        return true;
    }

    /// <summary>Tests the extreme sample positions using exactly the same rule as the rasterizer.</summary>
    /// <param name="bounds">The nonempty device bounds.</param>
    /// <param name="rectangle">The half-open rectangle in local units.</param>
    /// <param name="inverse">The axis-aligned device-to-local map.</param>
    /// <returns>True if the first and last sample on each device axis is inside.</returns>
    private static bool CoversBounds(SvgRasterSvgBounds bounds, SvgViewBox rectangle, Matrix3x2 inverse) =>
        SvgSamples.Pixel(bounds.Left, bounds.Top).Transform(inverse).Inside(rectangle) == SvgSamples.AllLanes
        && SvgSamples.Pixel(bounds.Right - 1, bounds.Bottom - 1).Transform(inverse).Inside(rectangle) == SvgSamples.AllLanes;
}
