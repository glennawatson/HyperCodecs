// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The common rectangle and higher-axis indices for one tiled FITS plane.</summary>
/// <param name="Width">The largest tile width in this plane.</param>
/// <param name="Height">The largest tile height in this plane.</param>
/// <param name="FirstRow">The first tile-table row for the selected higher-axis tile.</param>
/// <param name="Slice">The plane index within that tile.</param>
/// <param name="Slices">The number of planes actually stored in the tile.</param>
internal readonly record struct FitsTileGrid(int Width, int Height, int FirstRow, int Slice, int Slices)
{
    /// <summary>Maps one image plane to a tile table row and in-tile slice.</summary>
    /// <param name="axes">The full array dimensions.</param>
    /// <param name="tiles">The tile dimensions, where zero indicates a default size.</param>
    /// <param name="plane">The requested image plane.</param>
    /// <param name="rows">The declared number of tile table rows.</param>
    /// <returns>The selected plane's tile geometry.</returns>
    /// <exception cref="InvalidDataException">The grid does not match the declared table geometry.</exception>
    internal static FitsTileGrid Select(ReadOnlySpan<int> axes, ReadOnlySpan<int> tiles, int plane, int rows)
    {
        const int PlaneAxes = 2;
        const int HeightAxis = 1;
        var tileWidth = tiles[0] == 0 ? axes[0] : Math.Min(tiles[0], axes[0]);
        var tileHeight = tiles.Length < PlaneAxes ? 1 : Math.Min(Math.Max(1, tiles[HeightAxis]), axes[HeightAxis]);
        var rowStride = Count(axes[0], tileWidth);
        if (axes.Length >= PlaneAxes)
        {
            rowStride = Product(rowStride, Count(axes[HeightAxis], tileHeight), rows);
        }

        var first = 0;
        var slice = 0;
        var depth = 1;
        for (var axisIndex = PlaneAxes; axisIndex < axes.Length; axisIndex++)
        {
            var extent = axes[axisIndex];
            var index = plane % extent;
            plane /= extent;
            var size = Math.Max(1, tiles[axisIndex]);
            var tile = index / size;
            var nextStride = Product(rowStride, Count(extent, size), rows);
            first += tile * rowStride;
            var active = Math.Min(size, extent - (tile * size));
            var nextDepth = Product(depth, active, int.MaxValue);
            slice += (index % size) * depth;
            depth = nextDepth;
            rowStride = nextStride;
        }

        if (rowStride != rows)
        {
            throw new InvalidDataException("The FITS tile grid does not match the table's row count.");
        }

        return new(tileWidth, tileHeight, first, slice, depth);
    }

    /// <summary>Counts the whole and partial tiles along one FITS axis.</summary>
    /// <param name="size">The axis length.</param>
    /// <param name="tile">The tile length.</param>
    /// <returns>The number of tiles.</returns>
    internal static int Count(int size, int tile) => ((size - 1) / tile) + 1;

    /// <summary>Computes one bounded tile geometry product.</summary>
    /// <param name="left">The first factor.</param>
    /// <param name="right">The second factor.</param>
    /// <param name="limit">The largest admitted extent.</param>
    /// <returns>The validated extent.</returns>
    /// <exception cref="InvalidDataException">The result exceeds its specified bound.</exception>
    private static int Product(int left, int right, int limit)
    {
        var product = (long)left * right;
        return product <= limit ? (int)product : throw new InvalidDataException("The FITS tile geometry exceeds its bounds.");
    }
}
