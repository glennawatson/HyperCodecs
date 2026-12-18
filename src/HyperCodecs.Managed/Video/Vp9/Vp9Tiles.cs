// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Video.Vp9;

/// <summary>Processes separately coded VP9 section 6.4 tiles in raster order.</summary>
internal static class Vp9Tiles
{
    /// <summary>Decodes the entropy payloads of all frame tiles.</summary>
    /// <param name="data">The bytes after the two frame headers.</param>
    /// <param name="header">The frame's tile geometry.</param>
    /// <param name="picture">The prepared frame workspace.</param>
    /// <param name="coefficients">The coefficient models.</param>
    /// <param name="skips">The skip models.</param>
    /// <param name="cancellationToken">Cancels tile decoding.</param>
    internal static void Decode(
        ReadOnlySpan<byte> data,
        Vp9FrameHeader header,
        Vp9Picture picture,
        ReadOnlySpan<byte> coefficients,
        ReadOnlySpan<byte> skips,
        CancellationToken cancellationToken)
    {
        var rowCount = 1 << header.TileRowBits;
        var columnCount = 1 << header.TileColumnBits;
        for (var row = 0; row < rowCount; row++)
        {
            var firstRow = Offset(row, picture.Rows, header.TileRowBits);
            var height = Offset(row + 1, picture.Rows, header.TileRowBits) - firstRow;
            for (var column = 0; column < columnCount; column++)
            {
                var firstColumn = Offset(column, picture.Columns, header.TileColumnBits);
                var width = Offset(column + 1, picture.Columns, header.TileColumnBits) - firstColumn;
                var tile = new Vp9Block(firstRow, firstColumn, width, height);
                var length = row == rowCount - 1 && column == columnCount - 1 ? data.Length : ReadLength(ref data);
                var context = new Vp9TileContext(picture, firstColumn, coefficients, skips);
                DecodeTile(data[..length], tile, context, cancellationToken);
                data = data[length..];
            }
        }
    }

    /// <summary>Reads the bounded tile length and consumes its size field.</summary>
    /// <param name="data">The remaining frame payload.</param>
    /// <returns>The byte length of this tile.</returns>
    /// <exception cref="InvalidDataException">The tile exceeds the remaining packet payload.</exception>
    private static int ReadLength(ref ReadOnlySpan<byte> data)
    {
        if (data.Length <= sizeof(uint))
        {
            throw new InvalidDataException("The VP9 tile length is incomplete.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(data);
        data = data[sizeof(uint)..];
        if (length == 0 || length >= (uint)data.Length)
        {
            throw new InvalidDataException("The VP9 tile length exceeds its frame.");
        }

        return (int)length;
    }

    /// <summary>Converts a tile edge into a clipped mode-info grid coordinate.</summary>
    /// <param name="tile">The tile boundary index.</param>
    /// <param name="cells">The full extent of the mode-info grid.</param>
    /// <param name="bits">The base-two logarithm of the tile count.</param>
    /// <returns>The clipped coordinate.</returns>
    private static int Offset(int tile, int cells, int bits)
    {
        var superblocks = (cells + Vp9Picture.SuperblockSide - 1) / Vp9Picture.SuperblockSide;
        return Math.Min(((tile * superblocks) >> bits) * Vp9Picture.SuperblockSide, cells);
    }

    /// <summary>Reads a tile's superblocks through its bounded entropy decoder.</summary>
    /// <param name="data">The tile payload.</param>
    /// <param name="bounds">The tile rectangle in mode-info cells.</param>
    /// <param name="context">The tile reconstruction state.</param>
    /// <param name="cancellationToken">Cancels superblock reconstruction.</param>
    private static void DecodeTile(ReadOnlySpan<byte> data, Vp9Block bounds, scoped Vp9TileContext context, CancellationToken cancellationToken)
    {
        var reader = new Vp9BoolReader(data);
        var endRow = bounds.Row + bounds.Height;
        var endColumn = bounds.Column + bounds.Width;
        for (var row = bounds.Row; row < endRow; row += Vp9Picture.SuperblockSide)
        {
            context.Picture.BeginSuperblockRow();
            for (var column = bounds.Column; column < endColumn; column += Vp9Picture.SuperblockSide)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Vp9Partitions.Decode(ref reader, context, row, column, Vp9Picture.SuperblockSide);
                reader.CheckBounds();
            }
        }

        reader.Finish("tile");
    }
}
