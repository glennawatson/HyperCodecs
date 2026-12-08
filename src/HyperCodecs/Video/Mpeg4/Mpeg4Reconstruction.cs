// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Writes the inverse transform of a macroblock's blocks into the picture.</summary>
internal static class Mpeg4Reconstruction
{
    /// <summary>Writes the six blocks of an intra macroblock.</summary>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="interlaced">Whether the luminance blocks hold alternate rows of the macroblock.</param>
    /// <param name="blocks">The dequantised coefficients of the six blocks, one after the other.</param>
    internal static void WriteIntra(VideoFrame target, int column, int row, bool interlaced, scoped Span<int> blocks)
    {
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            var position = Locate(target, column, row, interlaced, block);
            Mpeg4InverseTransform.Put(blocks.Slice(block * Mpeg4Constants.BlockLength, Mpeg4Constants.BlockLength), PlaneOf(target, block).AsSpan(position.Start), position.Stride);
        }
    }

    /// <summary>Adds the residual of the coded blocks of an inter macroblock to its prediction.</summary>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="interlaced">Whether the luminance blocks hold alternate rows of the macroblock.</param>
    /// <param name="blocks">The dequantised coefficients of the six blocks, one after the other.</param>
    /// <param name="coded">A bit for each block that has coefficients, from bit 0 for the first block.</param>
    internal static void AddResidual(VideoFrame target, int column, int row, bool interlaced, scoped ReadOnlySpan<int> blocks, int coded)
    {
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            if ((coded & (1 << block)) == 0)
            {
                continue;
            }

            var position = Locate(target, column, row, interlaced, block);
            Mpeg4InverseTransform.Add(blocks.Slice(block * Mpeg4Constants.BlockLength, Mpeg4Constants.BlockLength), PlaneOf(target, block).AsSpan(position.Start), position.Stride);
        }
    }

    /// <summary>Finds the plane a block belongs to.</summary>
    /// <param name="target">The picture.</param>
    /// <param name="block">The block number.</param>
    /// <returns>The plane's samples.</returns>
    private static byte[] PlaneOf(VideoFrame target, int block)
    {
        if (block < Mpeg4Constants.LuminanceBlocks)
        {
            return target.Y;
        }

        return block == Mpeg4Constants.FirstChromaBlock ? target.U : target.V;
    }

    /// <summary>Finds where a block goes.</summary>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="interlaced">Whether the luminance blocks hold alternate rows of the macroblock.</param>
    /// <param name="block">The block number.</param>
    /// <returns>The index of the block's first sample in its plane and the distance between its rows.</returns>
    private static BlockPosition Locate(VideoFrame target, int column, int row, bool interlaced, int block)
    {
        if (block >= Mpeg4Constants.LuminanceBlocks)
        {
            return new((row * Mpeg4Constants.BlockSide * target.ChromaWidth) + (column * Mpeg4Constants.BlockSide), target.ChromaWidth);
        }

        var width = target.Width;
        var start = (row * Mpeg4Constants.MacroblockSide * width) + (column * Mpeg4Constants.MacroblockSide);
        var lower = interlaced ? width : Mpeg4Constants.BlockSide * width;
        var stride = interlaced ? width * Mpeg4Constants.Fields : width;
        return new(start + ((block & 1) * Mpeg4Constants.BlockSide) + ((block >> 1) * lower), stride);
    }

    /// <summary>Where a block is in its plane.</summary>
    /// <param name="Start">The index of the first sample.</param>
    /// <param name="Stride">The distance between rows of the block.</param>
    private readonly record struct BlockPosition(int Start, int Stride);
}
