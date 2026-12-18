// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>Maps the offset table to the image rectangles covered by its chunks.</summary>
/// <param name="Size">The data-window extent.</param>
/// <param name="BlockSize">The extent of a full chunk.</param>
/// <param name="Columns">The number of chunks in one horizontal row.</param>
/// <param name="Count">The number of entries in the offset table.</param>
/// <param name="Tiled">Whether each chunk carries a tile coordinate.</param>
internal readonly record struct OpenExrChunkGrid(ImageSize Size, ImageSize BlockSize, int Columns, int Count, bool Tiled)
{
    /// <summary>The number of scanlines in a full ZIP chunk.</summary>
    private const int ZipRows = 16;

    /// <summary>The number of header integers in a scanline chunk.</summary>
    private const int ScanlineFields = 2;

    /// <summary>The number of header integers in a tile chunk.</summary>
    private const int TileFields = 5;

    /// <summary>Gets the number of bytes preceding a chunk payload.</summary>
    internal int ChunkHeaderSize => (Tiled ? TileFields : ScanlineFields) * sizeof(int);

    /// <summary>Computes the regular grid of chunks in the data window.</summary>
    /// <param name="header">The pixel layout and chunk mode.</param>
    /// <returns>The grid for the image.</returns>
    /// <exception cref="NotSupportedException">The compression method is unsupported.</exception>
    internal static OpenExrChunkGrid Create(in OpenExrHeader header)
    {
        var rowsPerBlock = header.Compression switch
        {
            OpenExrCompression.None or OpenExrCompression.RunLength or OpenExrCompression.Zips => 1,
            OpenExrCompression.Zip => ZipRows,
            _ => throw new NotSupportedException($"OpenEXR compression method {(int)header.Compression} is unsupported."),
        };
        var size = header.Size;
        var tiled = header.TileSize.Width != 0;
        var block = tiled ? header.TileSize : new ImageSize(size.Width, rowsPerBlock);
        var columns = ((size.Width - 1) / block.Width) + 1;
        return new(size, block, columns, columns * (((size.Height - 1) / block.Height) + 1), tiled);
    }

    /// <summary>Gets the clipped output rectangle for the offset-table entry.</summary>
    /// <param name="index">The zero-based position in the offset table.</param>
    /// <returns>The image region covered by the chunk.</returns>
    internal OpenExrRegion GetRegion(int index)
    {
        var x = (index % Columns) * BlockSize.Width;
        var y = (index / Columns) * BlockSize.Height;
        return new(x, y, Math.Min(BlockSize.Width, Size.Width - x), Math.Min(BlockSize.Height, Size.Height - y));
    }

    /// <summary>Gets the encoded payload length after checking the stored chunk coordinate.</summary>
    /// <param name="chunk">The chunk header at the declared offset.</param>
    /// <param name="index">The expected position in the offset table.</param>
    /// <param name="firstY">The minimum absolute scanline coordinate.</param>
    /// <returns>The encoded payload length.</returns>
    /// <exception cref="InvalidDataException">The header coordinate does not identify the offset-table entry.</exception>
    internal int ReadPayloadLength(ReadOnlySpan<byte> chunk, int index, int firstY)
    {
        var reader = new OpenExrReader(chunk);
        var valid = Tiled ? MatchTileCoordinates(ref reader, index) : reader.ReadInt32() == firstY + (index * BlockSize.Height);
        if (!valid)
        {
            throw new InvalidDataException("OpenEXR chunk coordinates do not match the offset table.");
        }

        return reader.ReadInt32();
    }

    /// <summary>Checks tile coordinates and that the tile belongs to the base resolution.</summary>
    /// <param name="reader">The reader at the start of the tile chunk.</param>
    /// <param name="index">The expected position in the offset table.</param>
    /// <returns>Whether the tile coordinates match the entry.</returns>
    private bool MatchTileCoordinates(ref OpenExrReader reader, int index) =>
        reader.ReadInt32() == index % Columns
        && reader.ReadInt32() == index / Columns
        && reader.ReadInt32() == 0
        && reader.ReadInt32() == 0;
}
