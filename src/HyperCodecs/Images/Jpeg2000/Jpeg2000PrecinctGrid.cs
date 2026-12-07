// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The raster precinct partition of a tile resolution (T.800 B.6).</summary>
/// <param name="Bounds">The absolute resolution bounds.</param>
/// <param name="Sides">The nominal precinct dimensions.</param>
/// <param name="Count">The number of precinct columns and rows.</param>
internal readonly record struct Jpeg2000PrecinctGrid(Jpeg2000Bounds Bounds, ImageSize Sides, ImageSize Count)
{
    /// <summary>Finds the precinct partition that intersects a nonempty tile resolution.</summary>
    /// <param name="bounds">The bounds in the current resolution.</param>
    /// <param name="sides">The power-of-two precinct dimensions.</param>
    /// <returns>The precinct partition in resolution coordinates.</returns>
    internal static Jpeg2000PrecinctGrid Create(Jpeg2000Bounds bounds, ImageSize sides) =>
        new(bounds, sides, new(
            CountAxis(bounds.Left, bounds.Right, (uint)sides.Width),
            CountAxis(bounds.Top, bounds.Bottom, (uint)sides.Height)));

    /// <summary>Tests whether all samples of a tile lie in one default-size precinct.</summary>
    /// <param name="bounds">The nonempty tile bounds at full resolution.</param>
    /// <returns>Whether no resolution crosses a default precinct boundary.</returns>
    internal static bool FitsDefault(Jpeg2000Bounds bounds) =>
        CountAxis(bounds.Left, bounds.Right, Jpeg2000PrecinctSizes.DefaultSide) == 1
        && CountAxis(bounds.Top, bounds.Bottom, Jpeg2000PrecinctSizes.DefaultSide) == 1;

    /// <summary>Gets the clipped precinct bounds in resolution coordinates.</summary>
    /// <param name="column">The precinct's column in this partition.</param>
    /// <param name="row">The precinct's row in this partition.</param>
    /// <returns>The precinct intersected with the tile resolution.</returns>
    internal Jpeg2000Bounds Get(int column, int row)
    {
        var width = (uint)Sides.Width;
        var height = (uint)Sides.Height;
        var left = (Bounds.Left & ~(width - 1)) + ((uint)column * width);
        var top = (Bounds.Top & ~(height - 1)) + ((uint)row * height);
        return new(
            Math.Max(left, Bounds.Left),
            Math.Max(top, Bounds.Top),
            (uint)Math.Min((ulong)left + width, Bounds.Right),
            (uint)Math.Min((ulong)top + height, Bounds.Bottom));
    }

    /// <summary>Clamps the code-block partition to the precinct's subband dimensions (T.800 B-17 and B-18).</summary>
    /// <param name="nominal">The CCOD code-block dimensions before precinct clipping.</param>
    /// <param name="resolution">The resolution number, where zero contains only LL.</param>
    /// <returns>The effective code-block dimensions.</returns>
    internal ImageSize LimitBlocks(ImageSize nominal, int resolution)
    {
        var shift = resolution == 0 ? 0 : 1;
        return new(Math.Min(nominal.Width, Sides.Width >> shift), Math.Min(nominal.Height, Sides.Height >> shift));
    }

    /// <summary>Counts grid cells intersecting a nonempty half-open range.</summary>
    /// <param name="first">The first sample coordinate.</param>
    /// <param name="end">The exclusive end coordinate.</param>
    /// <param name="side">The grid cell size.</param>
    /// <returns>The number of cells on this axis.</returns>
    private static int CountAxis(uint first, uint end, uint side) => (int)(((end - 1) / side) - (first / side)) + 1;
}
