// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.ProRes;

/// <summary>The macroblock grid and the slice table of a progressive picture.</summary>
/// <param name="MacroblockWidth">The number of macroblock columns.</param>
/// <param name="MacroblockHeight">The number of macroblock rows.</param>
/// <param name="SliceCount">The total number of slices in the picture.</param>
internal readonly record struct ProResPictureLayout(int MacroblockWidth, int MacroblockHeight, int SliceCount)
{
    /// <summary>The luma width and height of a macroblock.</summary>
    internal const int MacroblockSide = 16;

    /// <summary>The logarithm of the target slice width in macroblocks.</summary>
    internal const int DesiredSliceLog2 = 3;

    /// <summary>The largest permissible slice width in macroblocks.</summary>
    internal const int DesiredSliceWidth = 1 << DesiredSliceLog2;

    /// <summary>Derives the grid and binary decomposition of each row as in SMPTE RDD 36 §6.2.</summary>
    /// <param name="options">The displayed dimensions.</param>
    /// <returns>The progressive picture layout.</returns>
    internal static ProResPictureLayout Create(ProResEncodingOptions options)
    {
        var columns = (options.Width + MacroblockSide - 1) / MacroblockSide;
        var rows = (options.Height + MacroblockSide - 1) / MacroblockSide;
        var slicesPerRow = (columns / DesiredSliceWidth) + BitOperations.PopCount((uint)(columns % DesiredSliceWidth));
        return new(columns, rows, rows * slicesPerRow);
    }

    /// <summary>Returns the largest single slice that fits at the current position.</summary>
    /// <param name="column">The leftmost remaining macroblock column.</param>
    /// <returns>A slice width of one, two, four, or eight macroblocks.</returns>
    internal int SliceWidth(int column)
    {
        var available = Math.Min(MacroblockWidth - column, DesiredSliceWidth);
        return 1 << BitOperations.Log2((uint)available);
    }
}
