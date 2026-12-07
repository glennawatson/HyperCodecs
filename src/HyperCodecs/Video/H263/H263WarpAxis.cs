// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The displacement on one axis at the four virtual corners, in units of 1/32 of a luma sample.</summary>
/// <param name="TopLeft">The displacement at the top-left corner.</param>
/// <param name="TopRight">The displacement at the top-right corner.</param>
/// <param name="BottomLeft">The displacement at the bottom-left corner.</param>
/// <param name="BottomRight">The displacement at the bottom-right corner.</param>
internal readonly record struct H263WarpAxis(int TopLeft, int TopRight, int BottomLeft, int BottomRight)
{
    /// <summary>Extrapolates visible displacements to the virtual corners of the Annex P grid.</summary>
    /// <param name="grid">The visible and virtual luma geometry.</param>
    /// <param name="translation">The movement at the origin in units of 1/32 of a luma sample.</param>
    /// <param name="across">The increase at the right edge in the same units.</param>
    /// <param name="down">The increase at the bottom edge in the same units.</param>
    /// <param name="crossTerm">The additional movement at the bottom-right corner in the same units.</param>
    /// <returns>The extrapolated displacement field.</returns>
    internal static H263WarpAxis Extrapolate(H263WarpGrid grid, int translation, int across, int down, int crossTerm)
    {
        var horizontal = (long)across * grid.VirtualWidth;
        var vertical = (long)down * grid.VirtualHeight;
        var area = (long)grid.Width * grid.Height;
        return new(
            translation,
            DivideRounded(((long)translation * grid.Width) + horizontal, grid.Width),
            DivideRounded(((long)translation * grid.Height) + vertical, grid.Height),
            DivideRounded(
                (translation * area) + (horizontal * grid.Height) + (vertical * grid.Width)
                + ((long)crossTerm * grid.VirtualWidth * grid.VirtualHeight),
                area));
    }

    /// <summary>Divides to the nearest integer, rounding ties away from zero.</summary>
    /// <param name="numerator">The signed dividend.</param>
    /// <param name="denominator">The positive divisor.</param>
    /// <returns>The rounded quotient.</returns>
    internal static int DivideRounded(long numerator, long denominator)
    {
        var adjustment = denominator >> 1;
        return (int)((numerator + (numerator < 0 ? -adjustment : adjustment)) / denominator);
    }
}
