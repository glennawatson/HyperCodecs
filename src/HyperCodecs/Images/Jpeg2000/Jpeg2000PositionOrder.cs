// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Merges the next precinct of each resolution in reference-grid order (T.800 B.12.1.3 through B.12.1.5).</summary>
internal static class Jpeg2000PositionOrder
{
    /// <summary>The number of bits in one unsigned reference-grid coordinate.</summary>
    private const int CoordinateBits = 32;

    /// <summary>Initializes the raster cursor for a resolution, or marks it exhausted if it has no samples.</summary>
    /// <param name="grid">The resolution's precinct grid or default for a resolution without samples.</param>
    /// <param name="tile">The tile bounds in the reference grid.</param>
    /// <param name="reduction">The number of dyadic reductions from the reference grid.</param>
    /// <returns>The first pending precinct cursor.</returns>
    internal static Jpeg2000PositionOrderCursor Start(in Jpeg2000PrecinctGrid grid, Jpeg2000Bounds tile, int reduction) =>
        grid.Count.Width == 0 ? new(default, -1, 0, 0) : Create(grid, tile, reduction, default, 0);

    /// <summary>Starts the raster traversal of one component-resolution precinct grid.</summary>
    /// <param name="grid">The component's grid at this resolution.</param>
    /// <param name="projection">The tile and its component's spacing in the reference grid.</param>
    /// <param name="component">The component index.</param>
    /// <returns>The head of this component's precincts.</returns>
    internal static Jpeg2000PositionOrderCursor StartSampled(in Jpeg2000PrecinctGrid grid, in Jpeg2000PositionOrderProjection projection, int component) =>
        grid.Count.Width == 0 ? new(default, -1, 0, component) : CreateSampled(grid, projection, default, component);

    /// <summary>Merges component-resolution cursors in one of the position-based orders from T.800 B.12.1.3–5.</summary>
    /// <param name="heads">The raster cursors in resolution-major order.</param>
    /// <param name="order">The progression and number of components.</param>
    /// <returns>The next cursor index, or negative one when exhausted.</returns>
    internal static int NextSampled(ReadOnlySpan<Jpeg2000PositionOrderCursor> heads, in Jpeg2000PositionSequence order)
    {
        var next = -1;
        var end = heads.Length;
        var componentFirst = order.Progression == Jpeg2000Progression.ComponentPositionResolutionLayer;
        for (var index = 0; index < end; index++)
        {
            if (heads[index].Column < 0)
            {
                continue;
            }

            if (next < 0 && order.Progression == Jpeg2000Progression.ResolutionPositionComponentLayer)
            {
                end = index - heads[index].Component + order.Components;
            }

            if (next < 0 || Precedes(heads[index], heads[next], componentFirst))
            {
                next = index;
            }
        }

        return next;
    }

    /// <summary>Finds the resolution of the next pending packet without visiting unoccupied reference-grid positions.</summary>
    /// <param name="heads">The earliest unconsumed packet of each resolution, in resolution order.</param>
    /// <param name="progression">The position-based packet order.</param>
    /// <returns>The next resolution, or negative one after the final packet.</returns>
    internal static int Next(ReadOnlySpan<Jpeg2000PositionOrderCursor> heads, Jpeg2000Progression progression)
    {
        var next = -1;
        var componentFirst = progression == Jpeg2000Progression.ComponentPositionResolutionLayer;
        for (var level = 0; level < heads.Length; level++)
        {
            if (heads[level].Column < 0)
            {
                continue;
            }

            if (progression == Jpeg2000Progression.ResolutionPositionComponentLayer)
            {
                return level;
            }

            if (next < 0 || Precedes(heads[level], heads[next], componentFirst))
            {
                next = level;
            }
        }

        return next;
    }

    /// <summary>Advances one resolution to its next component or precinct (T.800 B.12.1).</summary>
    /// <param name="cursor">The packet just read.</param>
    /// <param name="grid">The resolution's precinct grid.</param>
    /// <param name="reduction">The number of dyadic reductions from the reference grid.</param>
    /// <param name="order">The tile and progression parameters shared by all resolutions.</param>
    /// <returns>The next packet cursor for this resolution, or the exhausted cursor.</returns>
    internal static Jpeg2000PositionOrderCursor Advance(in Jpeg2000PositionOrderCursor cursor, in Jpeg2000PrecinctGrid grid, int reduction, in Jpeg2000PositionSequence order)
    {
        var componentFirst = order.Progression == Jpeg2000Progression.ComponentPositionResolutionLayer;
        var component = cursor.Component + 1;
        if (!componentFirst && component < order.Components)
        {
            return cursor with { Component = component };
        }

        var cell = NextCell(cursor, grid.Count.Width);
        if (cell.Row < grid.Count.Height)
        {
            return Create(grid, order.Tile, reduction, cell, componentFirst ? cursor.Component : 0);
        }

        return componentFirst && component < order.Components
            ? Create(grid, order.Tile, reduction, default, component)
            : new(default, -1, 0, 0);
    }

    /// <summary>Advances the cursor of a single component-resolution grid.</summary>
    /// <param name="cursor">The packet just read.</param>
    /// <param name="grid">The precinct grid of that component and resolution.</param>
    /// <param name="projection">The tile and its component's spacing in the reference grid.</param>
    /// <returns>The next packet or an exhausted cursor.</returns>
    internal static Jpeg2000PositionOrderCursor AdvanceSampled(in Jpeg2000PositionOrderCursor cursor, in Jpeg2000PrecinctGrid grid, in Jpeg2000PositionOrderProjection projection)
    {
        var cell = NextCell(cursor, grid.Count.Width);
        return cell.Row < grid.Count.Height
            ? CreateSampled(grid, projection, cell, cursor.Component)
            : new(default, -1, 0, cursor.Component);
    }

    /// <summary>Advances a precinct position by one cell in raster order.</summary>
    /// <param name="cursor">The current precinct.</param>
    /// <param name="columns">The number of precincts per row.</param>
    /// <returns>The next cell, possibly beyond the last row.</returns>
    private static Cell NextCell(in Jpeg2000PositionOrderCursor cursor, int columns) => cursor.Column + 1 == columns
        ? new(0, cursor.Row + 1)
        : new(cursor.Column + 1, cursor.Row);

    /// <summary>Compares two active cursors; ties stay in resolution order.</summary>
    /// <param name="candidate">The cursor from a later resolution.</param>
    /// <param name="current">The best cursor so far.</param>
    /// <param name="componentFirst">Whether components sort ahead of position.</param>
    /// <returns>Whether the candidate comes first.</returns>
    private static bool Precedes(in Jpeg2000PositionOrderCursor candidate, in Jpeg2000PositionOrderCursor current, bool componentFirst)
    {
        if (componentFirst && candidate.Component != current.Component)
        {
            return candidate.Component < current.Component;
        }

        return candidate.Position == current.Position ? candidate.Component < current.Component : candidate.Position < current.Position;
    }

    /// <summary>Maps a precinct's leading edge into the reference grid (T.800 B-20).</summary>
    /// <param name="grid">The resolution's precinct grid.</param>
    /// <param name="tile">The tile bounds in the reference grid.</param>
    /// <param name="reduction">The number of dyadic reductions from the reference grid.</param>
    /// <param name="cell">The precinct's column and row.</param>
    /// <param name="component">The component whose packet is next.</param>
    /// <returns>A cursor keyed by absolute reference-grid row and column.</returns>
    private static Jpeg2000PositionOrderCursor Create(in Jpeg2000PrecinctGrid grid, Jpeg2000Bounds tile, int reduction, Cell cell, int component)
    {
        var width = (uint)grid.Sides.Width;
        var height = (uint)grid.Sides.Height;
        var spacing = 1UL << reduction;
        var x = ProjectAxis(grid.Bounds.Left, tile.Left, width, cell.Column, spacing);
        var y = ProjectAxis(grid.Bounds.Top, tile.Top, height, cell.Row, spacing);
        return new(((ulong)y << CoordinateBits) | x, cell.Column, cell.Row, component);
    }

    /// <summary>Projects a subsampled precinct's scan position onto the tile reference grid (T.800 B-20).</summary>
    /// <param name="grid">The component's grid at the current resolution.</param>
    /// <param name="projection">The tile and reference-grid scale on each axis.</param>
    /// <param name="cell">The precinct within the grid.</param>
    /// <param name="component">The component index.</param>
    /// <returns>The cursor keyed by its absolute reference-grid position.</returns>
    private static Jpeg2000PositionOrderCursor CreateSampled(in Jpeg2000PrecinctGrid grid, in Jpeg2000PositionOrderProjection projection, Cell cell, int component)
    {
        var x = ProjectAxis(grid.Bounds.Left, projection.Tile.Left, (uint)grid.Sides.Width, cell.Column, projection.Horizontal);
        var y = ProjectAxis(grid.Bounds.Top, projection.Tile.Top, (uint)grid.Sides.Height, cell.Row, projection.Vertical);
        return new(((ulong)y << CoordinateBits) | x, cell.Column, cell.Row, component);
    }

    /// <summary>Projects the precinct lattice onto one axis of the reference grid.</summary>
    /// <param name="first">The reduced tile origin.</param>
    /// <param name="origin">The tile origin at full resolution.</param>
    /// <param name="side">The precinct size before reference-grid scaling.</param>
    /// <param name="index">The precinct index on this axis.</param>
    /// <param name="spacing">The reference-grid distance between reduced component samples.</param>
    /// <returns>The first reference-grid coordinate that visits the precinct.</returns>
    private static uint ProjectAxis(uint first, uint origin, uint side, int index, ulong spacing)
    {
        var mask = side - 1;
        return index == 0 && (first & mask) != 0 ? origin : (uint)(((first & ~mask) + ((uint)index * side)) * spacing);
    }

    /// <summary>The column and row of a precinct in the current resolution.</summary>
    /// <param name="Column">The precinct column.</param>
    /// <param name="Row">The precinct row.</param>
    private readonly record struct Cell(int Column, int Row);
}
