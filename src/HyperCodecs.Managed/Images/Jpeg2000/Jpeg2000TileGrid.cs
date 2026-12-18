// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The T.800 B.3 reference-grid partition, with tiles numbered in raster order.</summary>
/// <param name="Image">The complete image area.</param>
/// <param name="Left">The horizontal grid origin.</param>
/// <param name="Top">The vertical grid origin.</param>
/// <param name="Width">The nominal width of each tile.</param>
/// <param name="Height">The nominal height of each tile.</param>
/// <param name="Columns">The number of tiles across the image.</param>
/// <param name="Count">The total number of tiles.</param>
internal readonly record struct Jpeg2000TileGrid(Jpeg2000Bounds Image, uint Left, uint Top, uint Width, uint Height, int Columns, int Count)
{
    /// <summary>The maximum tile count in T.800 Table A.5. The final Isot value is reserved.</summary>
    private const int MaximumTiles = ushort.MaxValue;

    /// <summary>Gets the largest clipped tile width and height.</summary>
    internal ImageSize MaximumTileSize => new(
        LargestAxis(Image.Left, Image.Right, Left, Width, Columns),
        LargestAxis(Image.Top, Image.Bottom, Top, Height, Count / Columns));

    /// <summary>Validates the grid partition from SIZ.</summary>
    /// <param name="image">The previously validated image bounds.</param>
    /// <param name="left">The horizontal origin of the first tile.</param>
    /// <param name="top">The vertical origin of the first tile.</param>
    /// <param name="width">The tile width.</param>
    /// <param name="height">The tile height.</param>
    /// <returns>The nominal partition and the number of intersecting tiles.</returns>
    /// <exception cref="InvalidDataException">The first tile or total number of tiles does not conform to SIZ.</exception>
    internal static Jpeg2000TileGrid Create(Jpeg2000Bounds image, uint left, uint top, uint width, uint height)
    {
        if (left > image.Left || top > image.Top || width <= image.Left - left || height <= image.Top - top)
        {
            throw new InvalidDataException("The JPEG 2000 tile grid does not cover the image origin.");
        }

        var columns = ((image.Right - left - 1) / width) + 1;
        var count = (ulong)columns * (((image.Bottom - top - 1) / height) + 1);
        if (count > MaximumTiles)
        {
            throw new InvalidDataException("The JPEG 2000 tile count exceeds the SIZ limit.");
        }

        return new(image, left, top, width, height, (int)columns, (int)count);
    }

    /// <summary>Clips a tile's nominal rectangle to the image (T.800 B-3 and B-4).</summary>
    /// <param name="index">The validated raster tile index.</param>
    /// <returns>The tile's reference-grid coordinates.</returns>
    internal Jpeg2000Bounds GetTile(int index)
    {
        var row = Math.DivRem(index, Columns, out var column);
        var left = Left + ((uint)column * Width);
        var top = Top + ((uint)row * Height);
        return new(
            Math.Max(left, Image.Left),
            Math.Max(top, Image.Top),
            (uint)Math.Min((ulong)left + Width, Image.Right),
            (uint)Math.Min((ulong)top + Height, Image.Bottom));
    }

    /// <summary>Finds the largest clipped tile extent on one axis without walking the grid.</summary>
    /// <param name="start">The image's first coordinate.</param>
    /// <param name="end">The exclusive end of the image.</param>
    /// <param name="origin">The nominal start of the tile grid.</param>
    /// <param name="extent">The size of an unclipped tile.</param>
    /// <param name="count">The number of tiles along this axis.</param>
    /// <returns>The largest extent, which may be clipped at one or both ends.</returns>
    private static int LargestAxis(uint start, uint end, uint origin, uint extent, int count)
    {
        const int EdgeTiles = 2;
        return count switch
        {
            1 => (int)(end - start),
            EdgeTiles => (int)Math.Max(origin + extent - start, end - (origin + extent)),
            _ => (int)extent,
        };
    }
}
