// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>A decoded picture on the macroblock grid, with the motion a later bidirectional picture needs for direct prediction.</summary>
internal sealed class Mpeg4Picture
{
    /// <summary>Initializes a new instance of the <see cref="Mpeg4Picture"/> class.</summary>
    /// <param name="macroblockColumns">The number of macroblock columns.</param>
    /// <param name="macroblockRows">The number of macroblock rows.</param>
    internal Mpeg4Picture(int macroblockColumns, int macroblockRows)
    {
        MacroblockColumns = macroblockColumns;
        MacroblockRows = macroblockRows;
        MacroblockStride = macroblockColumns + 1;
        BlockStride = (macroblockColumns * Mpeg4Constants.LuminanceBlocksAcross) + 1;
        Samples = new(macroblockColumns * Mpeg4Constants.MacroblockSide, macroblockRows * Mpeg4Constants.MacroblockSide, 0);
        var blockCount = (((macroblockRows * Mpeg4Constants.LuminanceBlocksAcross) + Mpeg4Constants.Fields) * BlockStride) + Mpeg4Constants.Fields;
        VectorX = new int[blockCount];
        VectorY = new int[blockCount];
        var macroblockCount = (macroblockRows + Mpeg4Constants.Fields) * MacroblockStride;
        Flags = new byte[macroblockCount];
        FieldVectorX = new int[macroblockCount * Mpeg4Constants.Fields];
        FieldVectorY = new int[macroblockCount * Mpeg4Constants.Fields];
        FieldSelect = new byte[macroblockCount * Mpeg4Constants.Fields];
    }

    /// <summary>Gets or sets the presentation time of the packet the picture was decoded from.</summary>
    internal double Time { get; set; }

    /// <summary>Gets the number of macroblock columns.</summary>
    internal int MacroblockColumns { get; }

    /// <summary>Gets the number of macroblock rows.</summary>
    internal int MacroblockRows { get; }

    /// <summary>Gets the distance between macroblock rows in the per macroblock tables, which hold one spare column.</summary>
    internal int MacroblockStride { get; }

    /// <summary>Gets the distance between block rows in the motion vector tables, which hold one spare column.</summary>
    internal int BlockStride { get; }

    /// <summary>Gets the samples, which cover whole macroblocks.</summary>
    internal VideoFrame Samples { get; }

    /// <summary>Gets the horizontal forward motion vector of each luminance block.</summary>
    internal int[] VectorX { get; }

    /// <summary>Gets the vertical forward motion vector of each luminance block.</summary>
    internal int[] VectorY { get; }

    /// <summary>Gets the <see cref="Mpeg4MacroblockFlags"/> of each macroblock.</summary>
    internal byte[] Flags { get; }

    /// <summary>Gets the horizontal vectors of the two fields of each field predicted macroblock.</summary>
    internal int[] FieldVectorX { get; }

    /// <summary>Gets the vertical vectors of the two fields of each field predicted macroblock.</summary>
    internal int[] FieldVectorY { get; }

    /// <summary>Gets the reference field each field of each field predicted macroblock uses.</summary>
    internal byte[] FieldSelect { get; }

    /// <summary>Gets the index in the macroblock tables of a macroblock.</summary>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <returns>The index.</returns>
    internal int MacroblockIndex(int column, int row) => (row * MacroblockStride) + column;

    /// <summary>Gets the index in the motion vector tables of a luminance block.</summary>
    /// <param name="blockColumn">The block column, from -1 for the spare column on the left.</param>
    /// <param name="blockRow">The block row, from -1 for the spare row above.</param>
    /// <returns>The index.</returns>
    internal int BlockIndex(int blockColumn, int blockRow) => ((blockRow + 1) * BlockStride) + blockColumn + 1;
}
