// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Partitions a coded picture into free-running or rectangular slices.</summary>
/// <param name="PictureColumns">The total macroblock columns.</param>
/// <param name="PictureRows">The total macroblock rows.</param>
/// <param name="MacroblocksPerSlice">The upper bound on the slice's macroblock count.</param>
/// <param name="TileColumns">The rectangle's column count before clamping at the right edge, or zero for a free-running slice.</param>
/// <param name="TileRows">The rectangle's row count before clamping at the bottom edge, or zero for a free-running slice.</param>
/// <param name="ReverseOrder">Whether to emit slices in descending address order.</param>
internal readonly record struct H263SliceLayout(int PictureColumns, int PictureRows, int MacroblocksPerSlice, int TileColumns, int TileRows, bool ReverseOrder)
{
    /// <summary>Gets the number of slice headers to write.</summary>
    internal int Count => TileColumns == 0
        ? DivideRoundUp(PictureColumns * PictureRows, MacroblocksPerSlice)
        : DivideRoundUp(PictureColumns, TileColumns) * DivideRoundUp(PictureRows, TileRows);

    /// <summary>Builds a slice layout whose dimensions and area fit the requested limits.</summary>
    /// <param name="format">The coded picture dimensions.</param>
    /// <param name="options">The size limits and order of the slice headers.</param>
    /// <returns>The layout for the picture.</returns>
    internal static H263SliceLayout Create(H263Format format, H263SliceOptions options)
    {
        var macroblocks = Math.Min(options.MacroblocksPerSlice, format.Columns * format.Rows);
        if (options.ColumnsPerSlice == 0)
        {
            return new(format.Columns, format.Rows, macroblocks, 0, 0, options.UseArbitraryOrder);
        }

        var columns = Math.Min(Math.Min(options.ColumnsPerSlice, format.Columns), macroblocks);
        var rows = Math.Min(format.Rows, macroblocks / columns);
        return new(format.Columns, format.Rows, macroblocks, columns, rows, options.UseArbitraryOrder);
    }

    /// <summary>Finds the slice at the specified transmission index.</summary>
    /// <param name="index">The index in the bitstream.</param>
    /// <param name="quantizer">The quantizer signal at the start of the slice.</param>
    /// <returns>The slice region and number of macroblocks.</returns>
    internal H263SliceTile At(int index, int quantizer)
    {
        var addressOrder = ReverseOrder ? Count - 1 - index : index;
        if (TileColumns == 0)
        {
            var first = addressOrder * MacroblocksPerSlice;
            var count = Math.Min(MacroblocksPerSlice, (PictureColumns * PictureRows) - first);
            return new(new(first, 0, quantizer), count);
        }

        var tilesAcross = DivideRoundUp(PictureColumns, TileColumns);
        var row = addressOrder / tilesAcross;
        var column = addressOrder - (row * tilesAcross);
        var top = row * TileRows;
        var left = column * TileColumns;
        var columns = Math.Min(TileColumns, PictureColumns - left);
        var rows = Math.Min(TileRows, PictureRows - top);
        return new(new((top * PictureColumns) + left, columns, quantizer), columns * rows);
    }

    /// <summary>Counts the number of fixed-size tiles covering an axis or a macroblock run.</summary>
    /// <param name="count">The total number of elements.</param>
    /// <param name="size">The positive tile size.</param>
    /// <returns>The number of tiles including a partial tile.</returns>
    private static int DivideRoundUp(int count, int size) => ((count - 1) / size) + 1;
}
