// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// A path segment ready for the rasteriser, in 1/1024ths of a pixel: ordered top to bottom with its winding direction kept, clipped to
/// the image and never horizontal. Whole numbers make the coverage depend only on where the edge lies relative to the pixel grid, so
/// moving a shape by whole pixels moves its pixels exactly. At 20 bytes, three edges share a cache line.
/// </summary>
/// <param name="Top">The upper end's row coordinate.</param>
/// <param name="Bottom">The lower end's row coordinate, greater than <paramref name="Top"/>.</param>
/// <param name="TopX">The upper end's column coordinate.</param>
/// <param name="Run">The lower end's column coordinate less the upper end's.</param>
/// <param name="Direction">1 when the segment ran downward, -1 when it ran upward.</param>
[DebuggerDisplay("ShapeEdge Top {Top}, Bottom {Bottom}, TopX {TopX}, Run {Run}, Direction {Direction}")]
internal readonly record struct ShapeEdge(int Top, int Bottom, int TopX, int Run, int Direction)
{
    /// <summary>Gets the column where the edge crosses a row coordinate between its ends, rounded to the nearest step.</summary>
    /// <param name="y">The row coordinate.</param>
    /// <returns>The column coordinate.</returns>
    internal int ColumnAt(int y)
    {
        var rise = Bottom - Top;
        var offset = Math.DivRem((long)(y - Top) * Run, rise, out var remainder);

        // The remainder has the numerator's sign; rounding half away from zero keeps an edge and its mirror image symmetric.
        if (Math.Abs(remainder) << 1 >= rise)
        {
            offset += Math.Sign(remainder);
        }

        return TopX + (int)offset;
    }
}
