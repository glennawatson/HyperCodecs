// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.H263;

/// <summary>The macroblock traversal and available motion neighbours within a slice.</summary>
/// <param name="Start">The first macroblock.</param>
/// <param name="LeftColumn">The first column on subsequent rows.</param>
/// <param name="ColumnLimit">The exclusive right edge of the scan.</param>
/// <param name="PictureColumns">The total macroblock columns in the picture.</param>
internal readonly record struct H263SliceScan(H263MacroblockPosition Start, int LeftColumn, int ColumnLimit, int PictureColumns)
{
    /// <summary>Creates the scan from the slice's starting address and optional rectangle width.</summary>
    /// <param name="slice">The position and width from the slice header.</param>
    /// <param name="pictureColumns">The total macroblock columns.</param>
    /// <returns>The slice scan bounds.</returns>
    internal static H263SliceScan Create(H263SliceRegion slice, int pictureColumns)
    {
        var row = slice.FirstAddress / pictureColumns;
        var column = slice.FirstAddress - (row * pictureColumns);
        var left = slice.Columns == 0 ? 0 : column;
        var limit = slice.Columns == 0 ? pictureColumns : column + slice.Columns;
        return new(new(column, row), left, limit, pictureColumns);
    }

    /// <summary>Advances one macroblock in the slice's own scan order.</summary>
    /// <param name="position">The current macroblock.</param>
    /// <returns>The next position, which may be outside the picture at the end of the slice.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal H263MacroblockPosition Next(H263MacroblockPosition position) =>
        position.Column + 1 == ColumnLimit ? new(LeftColumn, position.Row + 1) : new(position.Column + 1, position.Row);

    /// <summary>Applies the slice and picture edge rules in section 6.1.1 before taking the median.</summary>
    /// <param name="above">Vectors for the preceding row, overwritten left to right.</param>
    /// <param name="left">The vector to the left, or zero at a row or slice boundary.</param>
    /// <param name="position">The current macroblock.</param>
    /// <returns>The differential motion vector predictor.</returns>
    internal H263MotionVector Predict(ReadOnlySpan<H263MotionVector> above, H263MotionVector left, H263MacroblockPosition position)
    {
        var upper = HasAbove(position.Column, position.Row) ? above[position.Column] : left;
        var right = position.Column + 1;
        H263MotionVector upperRight = default;
        if (right < PictureColumns)
        {
            upperRight = HasAbove(right, position.Row) ? above[right] : left;
        }

        return H263Motion.MedianPredictor(left, upper, upperRight);
    }

    /// <summary>Gets the available upper macroblock for overlapped prediction.</summary>
    /// <param name="above">The previous row's motion field.</param>
    /// <param name="position">The current macroblock position.</param>
    /// <returns>The motion state of an available upper macroblock.</returns>
    internal H263MotionFieldEntry? GetAbove(ReadOnlySpan<H263MotionFieldEntry> above, H263MacroblockPosition position) =>
        HasAbove(position.Column, position.Row) ? above[position.Column] : null;

    /// <summary>Gets the adjacent predictors in Figure F.1 within the slice boundaries.</summary>
    /// <param name="above">The motion vectors of the previous row.</param>
    /// <param name="left">The left vectors, or zero at a slice or row boundary.</param>
    /// <param name="position">The macroblock being predicted.</param>
    /// <returns>The available predictors, with null where the left candidate replaces an upper candidate.</returns>
    internal H263DifferentialNeighbours GetDifferentialNeighbours(ReadOnlySpan<H263MotionFieldEntry> above, in H263LumaMotion left, H263MacroblockPosition position)
    {
        var upper = GetAbove(above, position)?.Vectors;
        var right = position with { Column = position.Column + 1 };
        var upperRight = right.Column == PictureColumns ? default(H263LumaMotion) : GetAbove(above, right)?.Vectors;
        return new(left, upper, upperRight);
    }

    /// <summary>Checks whether an already decoded macroblock above the current row belongs to this slice.</summary>
    /// <param name="column">The column in the row above.</param>
    /// <param name="row">The current row.</param>
    /// <returns>Whether the previous row supplies a candidate at the requested column.</returns>
    private bool HasAbove(int column, int row)
    {
        // The second row of a free-running slice may extend left of its first macroblock.
        var previousRowStart = row == Start.Row + 1 ? Start.Column : LeftColumn;
        return row != Start.Row && column >= previousRowStart && column < ColumnLimit;
    }
}
