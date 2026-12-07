// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Avif;

/// <summary>The derived raster and ordered input tile counts in HEIF §6.6.2.3.</summary>
/// <param name="Size">The visible grid dimensions after right and bottom clipping.</param>
/// <param name="Columns">The number of tile columns.</param>
/// <param name="Rows">The number of tile rows.</param>
internal readonly record struct AvifGridLayout(ImageSize Size, int Columns, int Rows)
{
    /// <summary>The fixed tile dimension used by the monochrome grid writer.</summary>
    internal const int TileSide = Av1Palette.MaxBlock;

    /// <summary>The largest encoded grid item payload with 32-bit dimensions.</summary>
    internal const int MaximumPayload = 12;

    /// <summary>The grid header bytes before the output dimensions.</summary>
    private const int DimensionsOffset = sizeof(uint);

    /// <summary>The bit indicating 32-bit dimensions.</summary>
    private const int WideDimensions = 1;

    /// <summary>Gets the number of tile references.</summary>
    internal int Count => Columns * Rows;

    /// <summary>Creates a regular grid of independently coded tiles for the visible image.</summary>
    /// <param name="size">The positive image dimensions.</param>
    /// <returns>The rows and columns of the encoded grid.</returns>
    /// <exception cref="NotSupportedException">The dimensions exceed the grid's tile or reference limits.</exception>
    internal static AvifGridLayout Create(ImageSize size)
    {
        var columns = ((size.Width - 1) / TileSide) + 1;
        var rows = ((size.Height - 1) / TileSide) + 1;
        const int MaximumAxis = byte.MaxValue + 1;
        if (columns > MaximumAxis || rows > MaximumAxis || columns * rows >= ushort.MaxValue)
        {
            throw new NotSupportedException("The AVIF dimensions exceed the 64-pixel grid and item identifier limits.");
        }

        return new(size, columns, rows);
    }

    /// <summary>Reads the version-zero HEIF grid descriptor.</summary>
    /// <param name="payload">The complete derived item's descriptor, not a box header.</param>
    /// <returns>The visible dimensions and tile counts.</returns>
    /// <exception cref="InvalidDataException">The descriptor is truncated, malformed or has unrepresentable dimensions.</exception>
    internal static AvifGridLayout Read(ReadOnlySpan<byte> payload)
    {
        var reader = new AvifFields(payload);
        var version = reader.Byte();
        var flags = reader.Byte();
        var rows = reader.Byte() + 1;
        var columns = reader.Byte() + 1;
        var wide = flags == WideDimensions;
        var width = wide ? reader.UInt32() : reader.UInt16();
        var height = wide ? reader.UInt32() : reader.UInt16();
        if (version != 0 || flags > WideDimensions || reader.Length != 0 || width is 0 or > int.MaxValue || height is 0 or > int.MaxValue)
        {
            throw new InvalidDataException("Invalid HEIF grid descriptor.");
        }

        return new(new((int)width, (int)height), columns, rows);
    }

    /// <summary>Writes a grid descriptor using the narrowest legal dimension fields.</summary>
    /// <param name="destination">Storage for the largest descriptor.</param>
    /// <returns>The descriptor length.</returns>
    internal int Write(Span<byte> destination)
    {
        destination[0] = 0;
        destination[1] = (byte)(Size.Width > ushort.MaxValue || Size.Height > ushort.MaxValue ? WideDimensions : 0);
        destination[sizeof(ushort)] = (byte)(Rows - 1);
        destination[sizeof(ushort) + 1] = (byte)(Columns - 1);
        if (destination[1] == 0)
        {
            BinaryPrimitives.WriteUInt16BigEndian(destination[DimensionsOffset..], (ushort)Size.Width);
            BinaryPrimitives.WriteUInt16BigEndian(destination[(DimensionsOffset + sizeof(ushort))..], (ushort)Size.Height);
            return DimensionsOffset + sizeof(uint);
        }

        BinaryPrimitives.WriteUInt32BigEndian(destination[DimensionsOffset..], (uint)Size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(destination[(DimensionsOffset + sizeof(uint))..], (uint)Size.Height);
        return MaximumPayload;
    }

    /// <summary>Checks that equally sized tiles cover the declared dimensions without an unused row or column.</summary>
    /// <param name="tile">The coded tile dimensions.</param>
    /// <exception cref="InvalidDataException">The tile geometry does not cover the advertised raster.</exception>
    internal void ValidateTiles(ImageSize tile)
    {
        if (tile.Width < TileSide || tile.Height < TileSide || ((Size.Width - 1) / tile.Width) + 1 != Columns || ((Size.Height - 1) / tile.Height) + 1 != Rows)
        {
            throw new InvalidDataException("The AVIF grid tiles do not cover the declared raster.");
        }
    }

    /// <summary>Finds the visible portion of a tile in row-major order.</summary>
    /// <param name="index">The tile's zero-based index.</param>
    /// <param name="tile">The coded tile dimensions.</param>
    /// <returns>The pixel offset and clipped dimensions.</returns>
    internal AvifGridRegion Region(int index, ImageSize tile)
    {
        var x = (index % Columns) * tile.Width;
        var y = (index / Columns) * tile.Height;
        return new(((y * Size.Width) + x) * ImageSize.PixelBytes, new(Math.Min(tile.Width, Size.Width - x), Math.Min(tile.Height, Size.Height - y)));
    }
}
