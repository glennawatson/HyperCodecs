// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>
/// Adds one row's piece of an edge to the row's cells, in whole sub-pixel units. Each cell holds two numbers side by side, so one cache
/// line serves both: the height of edge inside it (its cover) and that height times twice the edge's mean position across the cell
/// (its area). A running sum of covers across the row, less each cell's area, gives every pixel's exact covered area.
/// </summary>
internal static class ShapeArea
{
    /// <summary>The numbers each cell holds.</summary>
    internal const int CellValues = 2;

    /// <summary>The sub-pixel steps in a pixel.</summary>
    private const int Steps = ShapeEdges.Steps;

    /// <summary>The bits of a sub-pixel step.</summary>
    private const int StepBits = ShapeEdges.StepBits;

    /// <summary>Adds a piece that lies within the image's columns.</summary>
    /// <param name="cells">The row's cells, cover then area for each.</param>
    /// <param name="piece">The piece.</param>
    /// <param name="touched">The cells written so far, widened to hold this piece's.</param>
    internal static void Add(Span<int> cells, in ShapePiece piece, ref ShapeTouched touched)
    {
        var (start, end, height, direction) = piece;
        var first = start >> StepBits;
        var last = end >> StepBits;
        touched = touched.Widen(Math.Min(first, last), Math.Max(first, last));
        if (first == last)
        {
            Accumulate(cells, first, height * direction, Within(start, first) + Within(end, first));
            return;
        }

        if (end > start)
        {
            AddRightward(cells, piece, first, last);
        }
        else
        {
            AddLeftward(cells, piece, first, last);
        }
    }

    /// <summary>Adds a piece that moves right across more than one cell.</summary>
    /// <param name="cells">The row's cells.</param>
    /// <param name="piece">The piece.</param>
    /// <param name="first">The cell of its upper end.</param>
    /// <param name="last">The cell of its lower end.</param>
    private static void AddRightward(Span<int> cells, in ShapePiece piece, int first, int last)
    {
        var (start, end, height, direction) = piece;
        var walk = ShapeWalk.Start(((first + 1) << StepBits) - start, end - start, height);
        Accumulate(cells, first, walk.Rise * direction, Within(start, first) + Steps);
        for (var cell = first + 1; cell < last; cell++)
        {
            walk = ShapeWalk.Next(walk);
            Accumulate(cells, cell, walk.Rise * direction, Steps);
        }

        Accumulate(cells, last, (height - walk.Height) * direction, Within(end, last));
    }

    /// <summary>Adds a piece that moves left across more than one cell.</summary>
    /// <param name="cells">The row's cells.</param>
    /// <param name="piece">The piece.</param>
    /// <param name="first">The cell of its upper end.</param>
    /// <param name="last">The cell of its lower end.</param>
    private static void AddLeftward(Span<int> cells, in ShapePiece piece, int first, int last)
    {
        var (start, end, height, direction) = piece;
        var walk = ShapeWalk.Start(start - (first << StepBits), start - end, height);
        Accumulate(cells, first, walk.Rise * direction, Within(start, first));
        for (var cell = first - 1; cell > last; cell--)
        {
            walk = ShapeWalk.Next(walk);
            Accumulate(cells, cell, walk.Rise * direction, Steps);
        }

        Accumulate(cells, last, (height - walk.Height) * direction, Steps + Within(end, last));
    }

    /// <summary>Adds a piece's height in one cell and its area term.</summary>
    /// <param name="cells">The row's cells.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="rise">The signed height inside the cell.</param>
    /// <param name="positions">The sum of where the piece enters and leaves the cell, 0 to 2,048 steps.</param>
    private static void Accumulate(Span<int> cells, int cell, int rise, int positions)
    {
        var at = cell * CellValues;
        cells[at] += rise;
        cells[at + 1] += rise * positions;
    }

    /// <summary>Gets a column's position inside a cell.</summary>
    /// <param name="x">The column in sub-pixel steps.</param>
    /// <param name="cell">The cell.</param>
    /// <returns>The position, 0 to 1,024 steps.</returns>
    private static int Within(int x, int cell) => x - (cell << StepBits);
}
