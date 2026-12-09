// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>How a picture is cut into coding tree blocks and tiles, with the scan conversions of 6.5.1 and 6.5.2.</summary>
[DebuggerDisplay("H265PictureLayout: {WidthInCodingTreeBlocks}x{HeightInCodingTreeBlocks} blocks, {TileColumns}x{TileRows} tiles")]
internal sealed class H265PictureLayout
{
    /// <summary>Initializes a new instance of the <see cref="H265PictureLayout"/> class.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <exception cref="InvalidDataException">The tile layout does not fit the picture.</exception>
    internal H265PictureLayout(H265SequenceParameterSet sequenceParameterSet, H265PictureParameterSet pictureParameterSet)
    {
        CodingTreeBlockLog2 = sequenceParameterSet.Blocks.CodingTreeBlockLog2;
        MinimumTransformBlockLog2 = sequenceParameterSet.Blocks.MinimumTransformBlockLog2;
        WidthInCodingTreeBlocks = sequenceParameterSet.WidthInCodingTreeBlocks;
        HeightInCodingTreeBlocks = sequenceParameterSet.HeightInCodingTreeBlocks;
        TileColumns = pictureParameterSet.Tiles.Columns;
        TileRows = pictureParameterSet.Tiles.Rows;
        ColumnBoundaries = Boundaries(WidthInCodingTreeBlocks, TileColumns, pictureParameterSet.Tiles.Uniform, pictureParameterSet.Tiles.ColumnWidths);
        RowBoundaries = Boundaries(HeightInCodingTreeBlocks, TileRows, pictureParameterSet.Tiles.Uniform, pictureParameterSet.Tiles.RowHeights);
        var count = WidthInCodingTreeBlocks * HeightInCodingTreeBlocks;
        RasterScanToTileScan = new int[count];
        TileScanToRasterScan = new int[count];
        TileIdentifierByTileScan = new int[count];
        TileIdentifierByRasterScan = new int[count];
        BuildScans();
        WidthInMinimumTransformBlocks = (sequenceParameterSet.Width + (1 << MinimumTransformBlockLog2) - 1) >> MinimumTransformBlockLog2;
        HeightInMinimumTransformBlocks = (sequenceParameterSet.Height + (1 << MinimumTransformBlockLog2) - 1) >> MinimumTransformBlockLog2;
        MinimumTransformBlockAddressZScan = BuildZScan();
    }

    /// <summary>Gets the base 2 logarithm of the coding tree block size.</summary>
    internal int CodingTreeBlockLog2 { get; }

    /// <summary>Gets the base 2 logarithm of the smallest transform block size.</summary>
    internal int MinimumTransformBlockLog2 { get; }

    /// <summary>Gets the coding tree blocks in a row.</summary>
    internal int WidthInCodingTreeBlocks { get; }

    /// <summary>Gets the rows of coding tree blocks.</summary>
    internal int HeightInCodingTreeBlocks { get; }

    /// <summary>Gets the smallest transform blocks in a row.</summary>
    internal int WidthInMinimumTransformBlocks { get; }

    /// <summary>Gets the rows of smallest transform blocks.</summary>
    internal int HeightInMinimumTransformBlocks { get; }

    /// <summary>Gets the tile columns.</summary>
    internal int TileColumns { get; }

    /// <summary>Gets the tile rows.</summary>
    internal int TileRows { get; }

    /// <summary>Gets the first coding tree block column of each tile column, then the picture width: one more entry than there are columns.</summary>
    internal int[] ColumnBoundaries { get; }

    /// <summary>Gets the first coding tree block row of each tile row, then the picture height.</summary>
    internal int[] RowBoundaries { get; }

    /// <summary>Gets the tile scan address of each coding tree block, by raster scan address.</summary>
    internal int[] RasterScanToTileScan { get; }

    /// <summary>Gets the raster scan address of each coding tree block, by tile scan address.</summary>
    internal int[] TileScanToRasterScan { get; }

    /// <summary>Gets the tile of each coding tree block, by tile scan address.</summary>
    internal int[] TileIdentifierByTileScan { get; }

    /// <summary>Gets the tile of each coding tree block, by raster scan address.</summary>
    internal int[] TileIdentifierByRasterScan { get; }

    /// <summary>Gets the z-scan order address of each smallest transform block, by raster position.</summary>
    internal int[] MinimumTransformBlockAddressZScan { get; }

    /// <summary>Gets the picture area in coding tree blocks.</summary>
    internal int CodingTreeBlockCount => RasterScanToTileScan.Length;

    /// <summary>Works out where each tile column or row starts (6-3 and 6-4).</summary>
    /// <param name="total">The coding tree blocks along the picture side.</param>
    /// <param name="count">The tiles along the side.</param>
    /// <param name="uniform">Whether the tiles are as equal as possible.</param>
    /// <param name="sizes">The sizes of all but the last tile when they are not uniform.</param>
    /// <returns>The start of each tile and the end of the last.</returns>
    /// <exception cref="InvalidDataException">The sizes add up to more than the side.</exception>
    private static int[] Boundaries(int total, int count, bool uniform, int[] sizes)
    {
        var boundaries = new int[count + 1];
        for (var index = 0; index < count; index++)
        {
            var size = uniform ? (((index + 1) * total) / count) - ((index * total) / count) : ExplicitSize(sizes, index, total - boundaries[index]);
            if (size <= 0)
            {
                throw new InvalidDataException("The H.265 tile layout does not fit the picture.");
            }

            boundaries[index + 1] = boundaries[index] + size;
        }

        return boundaries;
    }

    /// <summary>Gets the size of a tile from the sizes the picture parameter set lists, which leave out the last tile.</summary>
    /// <param name="sizes">The listed sizes.</param>
    /// <param name="index">The tile's index.</param>
    /// <param name="remaining">The size left for the last tile.</param>
    /// <returns>The size.</returns>
    private static int ExplicitSize(int[] sizes, int index, int remaining) => index < sizes.Length ? sizes[index] : remaining;

    /// <summary>Finds which tile a coding tree block column or row belongs to.</summary>
    /// <param name="boundaries">The start of each tile.</param>
    /// <param name="position">The column or row.</param>
    /// <returns>The tile's index.</returns>
    private static int TileIndex(int[] boundaries, int position)
    {
        var index = 0;
        while (position >= boundaries[index + 1])
        {
            index++;
        }

        return index;
    }

    /// <summary>Fills the raster and tile scan conversions and the tile numbers (6-5 to 6-8).</summary>
    private void BuildScans()
    {
        for (var rasterAddress = 0; rasterAddress < RasterScanToTileScan.Length; rasterAddress++)
        {
            var blockX = rasterAddress % WidthInCodingTreeBlocks;
            var blockY = rasterAddress / WidthInCodingTreeBlocks;
            var tileX = TileIndex(ColumnBoundaries, blockX);
            var tileY = TileIndex(RowBoundaries, blockY);
            var address = 0;
            for (var index = 0; index < tileX; index++)
            {
                address += (RowBoundaries[tileY + 1] - RowBoundaries[tileY]) * (ColumnBoundaries[index + 1] - ColumnBoundaries[index]);
            }

            for (var innerIndex = 0; innerIndex < tileY; innerIndex++)
            {
                address += WidthInCodingTreeBlocks * (RowBoundaries[innerIndex + 1] - RowBoundaries[innerIndex]);
            }

            address += ((blockY - RowBoundaries[tileY]) * (ColumnBoundaries[tileX + 1] - ColumnBoundaries[tileX])) + blockX - ColumnBoundaries[tileX];
            RasterScanToTileScan[rasterAddress] = address;
            TileScanToRasterScan[address] = rasterAddress;
            TileIdentifierByTileScan[address] = (tileY * TileColumns) + tileX;
            TileIdentifierByRasterScan[rasterAddress] = (tileY * TileColumns) + tileX;
        }
    }

    /// <summary>Fills the z-scan order address of each smallest transform block (6-10).</summary>
    /// <returns>The addresses.</returns>
    private int[] BuildZScan()
    {
        var zscan = new int[WidthInMinimumTransformBlocks * HeightInMinimumTransformBlocks];
        var shift = CodingTreeBlockLog2 - MinimumTransformBlockLog2;
        for (var y = 0; y < HeightInMinimumTransformBlocks; y++)
        {
            for (var x = 0; x < WidthInMinimumTransformBlocks; x++)
            {
                var address = RasterScanToTileScan[(WidthInCodingTreeBlocks * ((y << MinimumTransformBlockLog2) >> CodingTreeBlockLog2))
                    + ((x << MinimumTransformBlockLog2) >> CodingTreeBlockLog2)] << (shift << 1);
                for (var index = 0; index < shift; index++)
                {
                    var bitMask = 1 << index;
                    var weight = bitMask * bitMask;
                    address += ((bitMask & x) != 0 ? weight : 0) + ((bitMask & y) != 0 ? weight << 1 : 0);
                }

                zscan[(y * WidthInMinimumTransformBlocks) + x] = address;
            }
        }

        return zscan;
    }
}
