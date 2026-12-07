// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>Geometry of the dyadic transform and bitplane hierarchy.</summary>
internal static class FitsHCompressGeometry
{
    /// <summary>Enough levels for the largest positive signed dimension.</summary>
    internal const int MaximumLevels = 32;

    /// <summary>Rounds a dimension up when grouping adjacent positions in pairs.</summary>
    /// <param name="length">A nonzero axis extent.</param>
    /// <returns>The length of the low-frequency side or parent grid.</returns>
    internal static int Half(int length) => (length >> 1) + (length & 1);

    /// <summary>Writes level sizes from the finest grid up to, but not including, the singleton root.</summary>
    /// <param name="size">The initial grid.</param>
    /// <param name="destination">Space for all levels.</param>
    /// <returns>The count of recorded levels.</returns>
    internal static int Levels(ImageSize size, Span<ImageSize> destination)
    {
        var count = 0;
        while (size.Width > 1 || size.Height > 1)
        {
            destination[count] = size;
            count++;
            size = new(Half(size.Width), Half(size.Height));
        }

        return count;
    }

    /// <summary>Fills the four coefficient layouts in codestream order.</summary>
    /// <param name="size">The full transform size.</param>
    /// <param name="quadrants">Four slots for the resulting quadrants.</param>
    internal static void Quadrants(ImageSize size, Span<FitsHCompressQuadrant> quadrants)
    {
        const int LowerLeft = 2;
        var (width, height) = size;
        var left = Half(width);
        var top = Half(height);
        var lower = top * width;
        quadrants[0] = new(0, left, top, width);
        quadrants[1] = new(left, width - left, top, width);
        quadrants[LowerLeft] = new(lower, left, height - top, width);
        quadrants[^1] = new(lower + left, width - left, height - top, width);
    }
}
