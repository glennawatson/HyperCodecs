// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>One tile of a quarter turn: a block of source rows and columns.</summary>
/// <param name="Top">The first source row.</param>
/// <param name="Bottom">The source row after the last.</param>
/// <param name="Left">The first source column.</param>
/// <param name="Right">The source column after the last.</param>
[DebuggerDisplay("ImageTurnTile rows {Top} to {Bottom}, columns {Left} to {Right}")]
internal readonly record struct ImageTurnTile(int Top, int Bottom, int Left, int Right)
{
    /// <summary>
    /// Copies a tile of a clockwise quarter turn a source row at a time: source pixel (x, y) lands at column height - 1 - y of destination
    /// row x. Reads run along source rows; this order wins while the image sits in the cache.
    /// </summary>
    /// <param name="input">The source pixels.</param>
    /// <param name="output">The destination pixels.</param>
    /// <param name="size">The source size.</param>
    /// <param name="tile">The tile.</param>
    internal static void ClockwiseByRows(ReadOnlySpan<uint> input, Span<uint> output, ImageSize size, ImageTurnTile tile)
    {
        var (width, height) = size;
        for (var y = tile.Top; y < tile.Bottom; y++)
        {
            var source = input.Slice((y * width) + tile.Left, tile.Right - tile.Left);
            var column = height - 1 - y + (tile.Left * height);
            for (var x = 0; x < source.Length; x++)
            {
                output[column + (x * height)] = source[x];
            }
        }
    }

    /// <summary>
    /// Copies a tile of a clockwise quarter turn a destination row at a time. Writes run along destination rows; this order wins once the
    /// image outgrows the cache, where destination rows a power of two apart would otherwise evict each other.
    /// </summary>
    /// <param name="input">The source pixels.</param>
    /// <param name="output">The destination pixels.</param>
    /// <param name="size">The source size.</param>
    /// <param name="tile">The tile.</param>
    internal static void ClockwiseByColumns(ReadOnlySpan<uint> input, Span<uint> output, ImageSize size, ImageTurnTile tile)
    {
        var (width, height) = size;
        for (var x = tile.Left; x < tile.Right; x++)
        {
            var row = output.Slice(x * height, height);
            for (var y = tile.Top; y < tile.Bottom; y++)
            {
                row[height - 1 - y] = input[(y * width) + x];
            }
        }
    }
}
