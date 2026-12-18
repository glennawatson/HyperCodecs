// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Decodes VP9 sections 6.4.4 and 6.4.6 keyframe block flags and modes.</summary>
internal static class Vp9IntraBlocks
{
    /// <summary>The number of 4x4 positions along an 8x8 cell.</summary>
    private const int CellSide = 2;

    /// <summary>The number of 4x4 mode positions in one cell.</summary>
    private const int ModeCount = CellSide * CellSide;

    /// <summary>Decodes one lossless intra block and reconstructs its three planes.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="context">The tile reconstruction state.</param>
    /// <param name="block">The nominal mode-info rectangle.</param>
    /// <param name="shape">The sub-8x8 partition when several modes share the cell.</param>
    internal static void Decode(scoped ref Vp9BoolReader reader, scoped Vp9TileContext context, Vp9Block block, Vp9Partition shape)
    {
        var above = context.Picture.Above;
        var left = context.Picture.Left;
        var haveAbove = block.Row != 0;
        var haveLeft = block.Column != context.StartColumn;
        var leftIndex = block.Row & (Vp9Picture.SuperblockSide - 1);
        var aboveSkip = haveAbove ? above.Skips[block.Column] : 0;
        var leftSkip = haveLeft ? left.Skips[leftIndex] : 0;
        var skip = reader.Read(context.Skips[aboveSkip + leftSkip]);
        var topModes = above.Modes.Slice(block.Column << 1, block.Width << 1);
        var sideModes = left.Modes.Slice(leftIndex << 1, block.Height << 1);
        Span<byte> modes = stackalloc byte[ModeCount];
        ReadModes(ref reader, shape, topModes, sideModes, new(haveAbove, haveLeft, false), modes);
        var chroma = (byte)reader.ReadTree(Vp9IntraTables.ModesTree, Vp9IntraTables.Chroma.Slice(modes[^1] * Vp9IntraTables.ModeNodes, Vp9IntraTables.ModeNodes));
        Vp9Residual.Decode(ref reader, context, block, modes, chroma, skip);
        UpdateEdges(topModes, modes[CellSide], modes[^1]);
        UpdateEdges(sideModes, modes[1], modes[^1]);
        var skipFlag = skip ? (byte)1 : (byte)0;
        above.Skips.Slice(block.Column, block.Width).Fill(skipFlag);
        left.Skips.Slice(leftIndex, block.Height).Fill(skipFlag);
    }

    /// <summary>Reads the luma mode groups of one prediction block.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="shape">The sub-8x8 grouping.</param>
    /// <param name="top">The stored modes above the block.</param>
    /// <param name="left">The stored modes to the left.</param>
    /// <param name="edges">Whether outside modes are available.</param>
    /// <param name="modes">The decoded mode at each position in a 2x2 cell.</param>
    private static void ReadModes(
        scoped ref Vp9BoolReader reader,
        Vp9Partition shape,
        scoped ReadOnlySpan<byte> top,
        scoped ReadOnlySpan<byte> left,
        Vp9PredictionEdges edges,
        scoped Span<byte> modes)
    {
        var stepX = shape is Vp9Partition.Vertical or Vp9Partition.Split ? 1 : CellSide;
        var stepY = shape is Vp9Partition.Horizontal or Vp9Partition.Split ? 1 : CellSide;
        for (var y = 0; y < CellSide; y += stepY)
        {
            for (var x = 0; x < CellSide; x += stepX)
            {
                var aboveMode = y != 0 ? modes[x] : NeighborMode(top, x, edges.Above);
                var leftMode = x != 0 ? modes[y << 1] : NeighborMode(left, y, edges.Left);
                var offset = ((aboveMode * Vp9IntraTables.Modes) + leftMode) * Vp9IntraTables.ModeNodes;
                var mode = (byte)reader.ReadTree(Vp9IntraTables.ModesTree, Vp9IntraTables.Luma.Slice(offset, Vp9IntraTables.ModeNodes));
                StoreModes(modes, (y << 1) + x, stepX, stepY, mode);
            }
        }
    }

    /// <summary>Selects an intra mode from the current cell, an adjacent cell, or the default.</summary>
    /// <param name="modes">The neighboring cells' intra modes.</param>
    /// <param name="offset">The bordering transform position.</param>
    /// <param name="available">Whether the outside neighbor is available.</param>
    /// <returns>The mode used by the entropy model.</returns>
    private static byte NeighborMode(ReadOnlySpan<byte> modes, int offset, bool available) => available ? modes[offset] : (byte)Vp9IntraPrediction.Average;

    /// <summary>Fills the covered 4x4 prediction blocks with one mode.</summary>
    /// <param name="modes">The 2x2 cell's modes.</param>
    /// <param name="offset">The starting index.</param>
    /// <param name="width">The mode extent along a row.</param>
    /// <param name="height">The mode extent along a column.</param>
    /// <param name="mode">The mode to repeat.</param>
    private static void StoreModes(Span<byte> modes, int offset, int width, int height, byte mode)
    {
        modes.Slice(offset, width).Fill(mode);
        if (height == CellSide)
        {
            modes.Slice(offset + CellSide, width).Fill(mode);
        }
    }

    /// <summary>Stores the two possible neighbor modes for each cell along a block edge.</summary>
    /// <param name="positions">The edge cells.</param>
    /// <param name="first">The first 4x4 mode in each cell.</param>
    /// <param name="second">The second 4x4 mode in each cell.</param>
    private static void UpdateEdges(Span<byte> positions, byte first, byte second)
    {
        if (first == second)
        {
            positions.Fill(first);
            return;
        }

        positions[0] = first;
        positions[1] = second;
    }
}
