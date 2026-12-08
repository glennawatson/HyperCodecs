// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Predicts the constant coefficient and the first row or column of the coefficients of an intra block from its neighbours (ISO/IEC 14496-2 section 7.4.3).</summary>
internal static class Mpeg4IntraPrediction
{
    /// <summary>The block whose neighbours are all inside its own macroblock or the picture above and to the left, and so never sit in another packet.</summary>
    private const int LastLuminanceBlock = 3;

    /// <summary>The block above and to the right of the other luminance blocks.</summary>
    private const int SecondLuminanceBlock = 1;

    /// <summary>The block below the first luminance block.</summary>
    private const int ThirdLuminanceBlock = 2;

    /// <summary>The distance in the block store, in the units of the block row, between a block and its left neighbour.</summary>
    private const int LeftNeighbour = 1;

    /// <summary>Predicts the constant coefficient of a block.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number in the macroblock.</param>
    /// <param name="fromAbove">Receives whether the prediction comes from the block above rather than the block to the left.</param>
    /// <returns>The predicted constant coefficient, scaled to the full coefficient range.</returns>
    internal static int PredictConstant(Mpeg4PictureContext context, int block, out bool fromAbove)
    {
        var store = context.Intra;
        var index = store.BlockIndex(block, context.Column, context.Row);
        var wrap = store.Wrap(block);
        var found = LimitToPacket(
            context,
            block,
            new(store.GetConstant(index - LeftNeighbour), store.GetConstant(index - LeftNeighbour - wrap), store.GetConstant(index - wrap)));
        fromAbove = Math.Abs(found.Left - found.AboveLeft) < Math.Abs(found.AboveLeft - found.Above);
        return fromAbove ? found.Above : found.Left;
    }

    /// <summary>Adds the prediction to the quantised constant coefficient of a block and remembers the result for the blocks that follow.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number in the macroblock.</param>
    /// <param name="predicted">The prediction from <see cref="PredictConstant"/>.</param>
    /// <param name="difference">The quantised difference that was coded.</param>
    /// <returns>The quantised constant coefficient.</returns>
    internal static int ApplyConstant(Mpeg4PictureContext context, int block, int predicted, int difference)
    {
        var scale = block < Mpeg4Constants.LuminanceBlocks ? context.LumaAverageScale : context.ChromaAverageScale;
        var level = difference + ((predicted + (scale >> 1)) / scale);
        var index = context.Intra.BlockIndex(block, context.Column, context.Row);
        context.Intra.SetConstant(index, Math.Clamp(level * scale, 0, Mpeg4Constants.MaximumCoefficient));
        return level;
    }

    /// <summary>Adds the predicted first row or column to a block and remembers the block's own for the blocks that follow.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number in the macroblock.</param>
    /// <param name="fromAbove">Whether the prediction comes from the block above rather than the block to the left.</param>
    /// <param name="levels">The quantised levels of the block in raster order.</param>
    internal static void PredictDetailCoefficients(Mpeg4PictureContext context, int block, bool fromAbove, scoped Span<int> levels)
    {
        var store = context.Intra;
        var index = store.BlockIndex(block, context.Column, context.Row);
        if (context.Macroblock.PredictsCoefficients)
        {
            if (fromAbove)
            {
                AddFromAbove(context, block, index, levels);
            }
            else
            {
                AddFromLeft(context, block, index, levels);
            }
        }

        var edges = store.Edges(index);
        for (var offset = 1; offset <= Mpeg4Constants.EdgeValues; offset++)
        {
            edges[offset] = (short)levels[offset * Mpeg4Constants.BlockSide];
            edges[Mpeg4Constants.BlockSide + offset] = (short)levels[offset];
        }
    }

    /// <summary>Adds the first column of the block to the left.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <param name="index">The block's index in the store.</param>
    /// <param name="levels">The block's levels.</param>
    private static void AddFromLeft(Mpeg4PictureContext context, int block, int index, scoped Span<int> levels)
    {
        var store = context.Intra;
        var neighbour = store.Edges(index - LeftNeighbour);
        var rescale = context.Column != 0 && block is not (SecondLuminanceBlock or LastLuminanceBlock)
            && store.GetQuantiser(context.Column - 1, context.Row) != context.Quantiser;
        var neighbourQuantiser = rescale ? store.GetQuantiser(context.Column - 1, context.Row) : 1;
        for (var offset = 1; offset <= Mpeg4Constants.EdgeValues; offset++)
        {
            levels[offset * Mpeg4Constants.BlockSide] += rescale ? DivideRounded(neighbour[offset] * neighbourQuantiser, context.Quantiser) : neighbour[offset];
        }
    }

    /// <summary>Adds the first row of the block above.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <param name="index">The block's index in the store.</param>
    /// <param name="levels">The block's levels.</param>
    private static void AddFromAbove(Mpeg4PictureContext context, int block, int index, scoped Span<int> levels)
    {
        var store = context.Intra;
        var neighbour = store.Edges(index - store.Wrap(block));
        var rescale = context.Row != 0 && block is not (ThirdLuminanceBlock or LastLuminanceBlock)
            && store.GetQuantiser(context.Column, context.Row - 1) != context.Quantiser;
        var neighbourQuantiser = rescale ? store.GetQuantiser(context.Column, context.Row - 1) : 1;
        for (var offset = 1; offset <= Mpeg4Constants.EdgeValues; offset++)
        {
            var value = neighbour[Mpeg4Constants.BlockSide + offset];
            levels[offset] += rescale ? DivideRounded(value * neighbourQuantiser, context.Quantiser) : value;
        }
    }

    /// <summary>Replaces the neighbours that belong to the video packet before the current one with the default.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <param name="found">The stored constant coefficients of the neighbours.</param>
    /// <returns>The coefficients the block predicts from.</returns>
    private static Neighbours LimitToPacket(Mpeg4PictureContext context, int block, Neighbours found)
    {
        var packet = context.Packet;
        var atPacketStart = context.Column == packet.Column;
        var result = packet.IsFirstRow && block != LastLuminanceBlock ? LimitFirstRow(block, atPacketStart, found) : found;
        var firstOfPlane = block is 0 or Mpeg4Constants.FirstChromaBlock or Mpeg4Constants.SecondChromaBlock;
        return atPacketStart && context.Row == packet.Row + 1 && firstOfPlane ? result with { AboveLeft = Mpeg4Constants.DefaultPrediction } : result;
    }

    /// <summary>Replaces the neighbours that are missing on the first row of a video packet with the default.</summary>
    /// <param name="block">The block number.</param>
    /// <param name="atPacketStart">Whether the macroblock is the first of the packet.</param>
    /// <param name="found">The stored constant coefficients of the neighbours.</param>
    /// <returns>The coefficients the block predicts from.</returns>
    private static Neighbours LimitFirstRow(int block, bool atPacketStart, Neighbours found)
    {
        const int missing = Mpeg4Constants.DefaultPrediction;
        var rowAboveMissing = block != ThirdLuminanceBlock;
        var leftMissing = block != SecondLuminanceBlock && atPacketStart;
        return new(
            leftMissing ? missing : found.Left,
            rowAboveMissing || leftMissing ? missing : found.AboveLeft,
            rowAboveMissing ? missing : found.Above);
    }

    /// <summary>Divides rounding half away from zero.</summary>
    /// <param name="value">The numerator.</param>
    /// <param name="divisor">The positive divisor.</param>
    /// <returns>The rounded quotient.</returns>
    private static int DivideRounded(int value, int divisor) => (value >= 0 ? value + (divisor >> 1) : value - (divisor >> 1)) / divisor;

    /// <summary>The stored constant coefficients of the three neighbours a block predicts from.</summary>
    /// <param name="Left">The block to the left.</param>
    /// <param name="AboveLeft">The block above and to the left.</param>
    /// <param name="Above">The block above.</param>
    private readonly record struct Neighbours(int Left, int AboveLeft, int Above);
}
