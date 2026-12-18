// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Where one block of the grid lies in the picture. The grid starts at the bottom left, and a block's lines run from its bottom to its top.</summary>
/// <param name="Column">The block's column, counted from the left.</param>
/// <param name="Row">The block's row, counted from the bottom.</param>
/// <param name="X">The first pixel column of the block.</param>
/// <param name="BottomLine">The number of picture lines below the block.</param>
/// <param name="Width">The width of the block in pixels, less than the block width at the right edge.</param>
/// <param name="Height">The height of the block in pixels, less than the block height at the top edge.</param>
internal readonly record struct ScreenVideoBlock(int Column, int Row, int X, int BottomLine, int Width, int Height)
{
    /// <summary>Places a block.</summary>
    /// <param name="header">The picture's sizes.</param>
    /// <param name="column">The block's column, counted from the left.</param>
    /// <param name="row">The block's row, counted from the bottom.</param>
    /// <returns>The block.</returns>
    internal static ScreenVideoBlock At(in ScreenVideoHeader header, int column, int row)
    {
        var x = column * header.BlockWidth;
        var bottomLine = row * header.BlockHeight;
        return new(column, row, x, bottomLine, Math.Min(header.BlockWidth, header.ImageWidth - x), Math.Min(header.BlockHeight, header.ImageHeight - bottomLine));
    }

    /// <summary>Gets the position of the block in a grid, counting from the bottom left along each row.</summary>
    /// <param name="columns">The number of columns in the grid.</param>
    /// <returns>The block's number.</returns>
    internal int Index(int columns) => (Row * columns) + Column;
}
