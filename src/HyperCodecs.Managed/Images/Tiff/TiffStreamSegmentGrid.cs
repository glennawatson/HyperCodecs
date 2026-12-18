// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The strip or tile grid and its segment table fields.</summary>
/// <param name="Tiled">Whether all segments must decode to padded tile dimensions.</param>
/// <param name="Width">The stored segment width.</param>
/// <param name="Height">The nominal stored segment height.</param>
/// <param name="Columns">The number of segments per row.</param>
/// <param name="Count">The number of segments.</param>
/// <param name="Offsets">The strip or tile offset tag.</param>
/// <param name="Lengths">The strip or tile byte-count tag.</param>
internal readonly record struct TiffStreamSegmentGrid(
    bool Tiled,
    int Width,
    int Height,
    int Columns,
    int Count,
    TiffStreamField Offsets,
    TiffStreamField Lengths)
{
    /// <summary>Validates the offset and length tables for one or more component planes.</summary>
    /// <param name="directory">The page directory.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="planes">The number of grids stored in plane order.</param>
    /// <returns>The geometry and data sources for one plane's grid.</returns>
    /// <exception cref="InvalidDataException">The field counts disagree with the grids.</exception>
    internal static TiffStreamSegmentGrid Read(in TiffStreamDirectory directory, ImageSize size, int planes)
    {
        var tileOffsets = directory.FindField(TiffStreamTag.TileOffsets);
        var tiled = tileOffsets.HasValue;
        var width = tiled ? ReadDimension(directory, TiffStreamTag.TileWidth) : size.Width;
        var height = tiled ? ReadDimension(directory, TiffStreamTag.TileHeight) : ReadRowsPerStrip(directory, size.Height);
        var offsets = tileOffsets ?? directory.FindField(TiffStreamTag.StripOffsets);
        var lengths = directory.FindField(tiled ? TiffStreamTag.TileLengths : TiffStreamTag.StripLengths);
        var columns = ((size.Width - 1) / width) + 1;
        var count = (long)columns * (((size.Height - 1) / height) + 1);
        var maximumCount = int.MaxValue / planes;
        if (count > maximumCount || offsets is not { } offsetField || lengths is not { } lengthField
            || offsetField.Entry.Count != (ulong)(count * planes) || lengthField.Entry.Count != offsetField.Entry.Count)
        {
            throw new InvalidDataException("TIFF strip or tile counts do not match the page dimensions.");
        }

        return new(tiled, width, height, columns, (int)count, offsetField, lengthField);
    }

    /// <summary>Reads a tile width or height.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <param name="tag">Tile width or tile height.</param>
    /// <returns>The dimension.</returns>
    /// <exception cref="InvalidDataException">The dimension is missing or too large.</exception>
    private static int ReadDimension(in TiffStreamDirectory directory, TiffStreamTag tag)
    {
        var value = directory.GetScalar(tag, 0);
        return value is > 0 and <= int.MaxValue ? (int)value : throw new InvalidDataException("Invalid TIFF tile dimensions.");
    }

    /// <summary>Reads rows per strip, clipping the default all-rows value to the page.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <param name="height">The page height.</param>
    /// <returns>Rows per strip unless the single strip is shorter.</returns>
    /// <exception cref="InvalidDataException">Rows per strip is zero.</exception>
    private static int ReadRowsPerStrip(in TiffStreamDirectory directory, int height)
    {
        var rows = directory.GetScalar(TiffStreamTag.RowsPerStrip, uint.MaxValue);
        return rows == 0 ? throw new InvalidDataException("TIFF rows per strip must be positive.") : (int)Math.Min(rows, (ulong)height);
    }
}
