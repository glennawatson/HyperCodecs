// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>
/// The constant coefficients and the first row and column of the coefficients of every block of the picture being decoded, which the
/// blocks that come after predict from (ISO/IEC 14496-2 section 7.4.3). Blocks outside the picture predict a flat default.
/// </summary>
internal sealed class Mpeg4IntraStore
{
    /// <summary>The number of macroblocks that sit between a macroblock row and the one that follows it in the spare chroma rows.</summary>
    private const int SecondPlaneRowOffset = 2;

    /// <summary>The spare chroma row above each colour plane.</summary>
    private const int ChromaSpareRows = 1;

    /// <summary>The constant coefficient of each block, with a spare row above and a spare column to the left.</summary>
    private readonly short[] _constants;

    /// <summary>The first column then the first row of the coefficients of each block, in the same layout as the constants.</summary>
    private readonly short[] _edges;

    /// <summary>The quantiser each macroblock of the picture used.</summary>
    private readonly byte[] _quantisers;

    /// <summary>The number of macroblock rows.</summary>
    private readonly int _rows;

    /// <summary>The distance between luminance block rows.</summary>
    private readonly int _lumaStride;

    /// <summary>The distance between chroma block rows, which is also the distance between macroblock rows in the quantiser table.</summary>
    private readonly int _chromaStride;

    /// <summary>The index of the block at the top left of the picture.</summary>
    private readonly int _origin;

    /// <summary>The index where the first chroma block of the first macroblock row sits, less its column.</summary>
    private readonly int _chromaStart;

    /// <summary>Initializes a new instance of the <see cref="Mpeg4IntraStore"/> class.</summary>
    /// <param name="macroblockColumns">The number of macroblock columns.</param>
    /// <param name="macroblockRows">The number of macroblock rows.</param>
    internal Mpeg4IntraStore(int macroblockColumns, int macroblockRows)
    {
        _rows = macroblockRows;
        _lumaStride = (macroblockColumns * Mpeg4Constants.LuminanceBlocksAcross) + 1;
        _chromaStride = macroblockColumns + 1;
        _origin = _lumaStride + 1;
        _chromaStart = _lumaStride * macroblockRows * Mpeg4Constants.LuminanceBlocksAcross;
        var blockCount = (_lumaStride * ((macroblockRows * Mpeg4Constants.LuminanceBlocksAcross) + 1))
            + (Mpeg4Constants.Fields * _chromaStride * (macroblockRows + 1)) + _origin;
        _constants = new short[blockCount];
        _edges = new short[blockCount * Mpeg4Constants.PredictionValues];
        _quantisers = new byte[_chromaStride * (macroblockRows + 1)];
        Reset();
    }

    /// <summary>Makes every block predict the default, as at the start of a picture.</summary>
    internal void Reset()
    {
        Array.Fill(_constants, (short)Mpeg4Constants.DefaultPrediction);
        Array.Clear(_edges);
    }

    /// <summary>Gets the index of a block in the stored tables.</summary>
    /// <param name="block">The block number in the macroblock.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <returns>The index.</returns>
    internal int BlockIndex(int block, int column, int row) =>
        _origin + block switch
        {
            < Mpeg4Constants.LuminanceBlocks => (_lumaStride * ((row * Mpeg4Constants.LuminanceBlocksAcross) + (block >> 1))) + (column * Mpeg4Constants.LuminanceBlocksAcross) + (block & 1),
            Mpeg4Constants.FirstChromaBlock => (_chromaStride * (row + ChromaSpareRows)) + _chromaStart + column,
            _ => (_chromaStride * (row + _rows + SecondPlaneRowOffset)) + _chromaStart + column,
        };

    /// <summary>Gets the distance between a block and the block above it.</summary>
    /// <param name="block">The block number in the macroblock.</param>
    /// <returns>The distance in blocks.</returns>
    internal int Wrap(int block) => block < Mpeg4Constants.LuminanceBlocks ? _lumaStride : _chromaStride;

    /// <summary>Gets the stored constant coefficient of a block.</summary>
    /// <param name="index">The block index.</param>
    /// <returns>The stored value, scaled to the full coefficient range.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int GetConstant(int index) => _constants[index];

    /// <summary>Stores the constant coefficient of a block.</summary>
    /// <param name="index">The block index.</param>
    /// <param name="value">The value, scaled to the full coefficient range.</param>
    internal void SetConstant(int index, int value) => _constants[index] = (short)value;

    /// <summary>Gets the edge values of a block.</summary>
    /// <param name="index">The block index.</param>
    /// <returns>The sixteen stored values: the first column below the corner, then the first row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<short> Edges(int index) => _edges.AsSpan(index * Mpeg4Constants.PredictionValues, Mpeg4Constants.PredictionValues);

    /// <summary>Gets the quantiser the macroblock at a position used, or 0 when the position is outside the picture.</summary>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <returns>The quantiser.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int GetQuantiser(int column, int row) => _quantisers[(row * _chromaStride) + column];

    /// <summary>Records the quantiser a macroblock used.</summary>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="quantiser">The quantiser.</param>
    internal void SetQuantiser(int column, int row, int quantiser) => _quantisers[(row * _chromaStride) + column] = (byte)quantiser;

    /// <summary>Resets what a macroblock that is not intra coded leaves for its neighbours.</summary>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    internal void ClearMacroblock(int column, int row)
    {
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            var index = BlockIndex(block, column, row);
            _constants[index] = Mpeg4Constants.DefaultPrediction;

            // The top left luminance block's edges are only read by the blocks of its own macroblock.
            if (block != 0)
            {
                Edges(index).Clear();
            }
        }
    }

    /// <summary>
    /// Clears the edges of the blocks that sit before a macroblock in coding order, so that a video packet which starts at the
    /// macroblock does not predict from the packet before it.
    /// </summary>
    /// <param name="column">The first macroblock column of the packet.</param>
    /// <param name="row">The first macroblock row of the packet.</param>
    internal void ClearBefore(int column, int row)
    {
        var lumaStart = _origin + (((row * Mpeg4Constants.LuminanceBlocksAcross) - 1) * _lumaStride) + (column * Mpeg4Constants.LuminanceBlocksAcross) - 1;
        ClearEdges(lumaStart, (_lumaStride * Mpeg4Constants.Fields) + 1);
        var firstPlane = _origin + _chromaStart + (_chromaStride * row) + column - 1;
        ClearEdges(firstPlane, _chromaStride + 1);
        var secondPlane = _origin + _chromaStart + (_chromaStride * (row + _rows + ChromaSpareRows)) + column - 1;
        ClearEdges(secondPlane, _chromaStride + 1);
    }

    /// <summary>Zeroes the edges of a run of blocks, ignoring the part that falls outside the tables.</summary>
    /// <param name="start">The index of the first block.</param>
    /// <param name="count">The number of blocks.</param>
    private void ClearEdges(int start, int count)
    {
        var first = Math.Max(start, 0);
        var last = Math.Min(start + count, _constants.Length);
        if (first < last)
        {
            _edges.AsSpan(first * Mpeg4Constants.PredictionValues, (last - first) * Mpeg4Constants.PredictionValues).Clear();
        }
    }
}
