// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tiff;

/// <summary>The spatial arrangement of strips or tiles on a TIFF page.</summary>
/// <param name="Size">The visible page dimensions.</param>
/// <param name="Width">The encoded width of a strip or tile.</param>
/// <param name="Height">The encoded height of a full strip or tile.</param>
/// <param name="Tiled">Whether edge segments include padded rows.</param>
internal readonly record struct TiffGeometry(ImageSize Size, int Width, int Height, bool Tiled)
{
    /// <summary>Gets the number of strips or tiles across the page.</summary>
    internal int Across => ((Size.Width - 1) / Width) + 1;

    /// <summary>Gets the number of strips or tiles down the page.</summary>
    internal int Down => ((Size.Height - 1) / Height) + 1;

    /// <summary>Reads the strip or tile geometry of a page.</summary>
    /// <param name="fields">The selected directory.</param>
    /// <param name="size">The visible page dimensions.</param>
    /// <returns>The encoded segment dimensions and placement.</returns>
    /// <exception cref="InvalidDataException">The segment dimensions are absent or invalid for the page.</exception>
    internal static TiffGeometry Read(TiffPageFields fields, ImageSize size)
    {
        var width = fields.Scalar(TiffTag.TileWidth, 0);
        var height = fields.Scalar(TiffTag.TileHeight, 0);
        if (width == 0 && height == 0)
        {
            var rows = fields.Scalar(TiffTag.RowsPerStrip, uint.MaxValue);
            if (rows == 0)
            {
                throw new InvalidDataException("TIFF RowsPerStrip must be positive.");
            }

            return new(size, size.Width, (int)Math.Min(rows, (uint)size.Height), false);
        }

        if (!IsTileDimension(width) || !IsTileDimension(height))
        {
            throw new InvalidDataException("TIFF tile dimensions must be positive multiples of 16.");
        }

        return new(size, (int)width, (int)height, true);
    }

    /// <summary>Checks the tile multiple and the supported span range.</summary>
    /// <param name="value">The stored tile dimension.</param>
    /// <returns>Whether the dimension is a positive multiple of 16.</returns>
    internal static bool IsTileDimension(uint value)
    {
        const int TileMultiple = 16;
        return value is > 0 and <= int.MaxValue && (value % TileMultiple) == 0;
    }

    /// <summary>Computes the clipped placement of a spatial segment.</summary>
    /// <param name="index">The row-major spatial segment index.</param>
    /// <returns>The visible rectangle and number of encoded rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TiffSegmentRectangle Place(int index)
    {
        var across = Across;
        return Place(index % across, index / across);
    }

    /// <summary>Computes placement by grid coordinates without narrowing the total segment count.</summary>
    /// <param name="column">The horizontal grid index.</param>
    /// <param name="row">The vertical grid index.</param>
    /// <returns>The visible rectangle and number of encoded rows.</returns>
    internal TiffSegmentRectangle Place(int column, int row)
    {
        var x = column * Width;
        var y = row * Height;
        var width = Math.Min(Width, Size.Width - x);
        var height = Math.Min(Height, Size.Height - y);
        return new(x, y, width, height, Tiled ? Height : height);
    }
}
