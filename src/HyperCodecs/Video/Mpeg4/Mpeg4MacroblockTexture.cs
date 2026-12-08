// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the six blocks of a macroblock and turns their levels into transform coefficients.</summary>
internal static class Mpeg4MacroblockTexture
{
    /// <summary>The bit of the coded block pattern that says the first block has coefficients.</summary>
    private const int FirstBlockBit = 1 << (Mpeg4Constants.BlocksPerMacroblock - 1);

    /// <summary>Reads the six blocks of a macroblock that has no partitions.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state, whose macroblock has had its header read.</param>
    /// <exception cref="InvalidDataException">A block is not valid.</exception>
    internal static void ReadBlocks(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        var useConstantCode = !macroblock.IsIntra || context.Quantiser < context.Header.ConstantCoefficientThreshold;
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            var coded = (macroblock.CodedBlocks & (FirstBlockBit >> block)) != 0;
            if (macroblock.IsIntra)
            {
                ReadIntraBlock(ref bits, context, block, coded, useConstantCode, false);
            }
            else if (coded)
            {
                ReadInterBlock(ref bits, context, block);
            }
        }
    }

    /// <summary>Reads one block of an intra macroblock.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <param name="coded">Whether the block has coefficients besides its constant coefficient.</param>
    /// <param name="useConstantCode">Whether the constant coefficient has a code of its own rather than being the first coefficient.</param>
    /// <param name="partitioned">Whether the constant coefficient was read in an earlier partition.</param>
    /// <exception cref="InvalidDataException">The block is not valid.</exception>
    internal static void ReadIntraBlock(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int block, bool coded, bool useConstantCode, bool partitioned)
    {
        var macroblock = context.Macroblock;
        var levels = macroblock.Blocks.AsSpan(block * Mpeg4Constants.BlockLength, Mpeg4Constants.BlockLength);
        var predicted = Mpeg4IntraPrediction.PredictConstant(context, block, out var fromAbove);
        var position = -1;
        if (useConstantCode)
        {
            levels[0] = partitioned
                ? ReadStoredConstant(context, block, out fromAbove)
                : Mpeg4IntraPrediction.ApplyConstant(context, block, predicted, Mpeg4BlockReader.ReadConstantDifference(ref bits, block < Mpeg4Constants.LuminanceBlocks));
            position = 0;
        }

        if (coded)
        {
            var scan = Mpeg4ScanOrders.Select(context.Header.AlternateVerticalScan, macroblock.PredictsCoefficients, fromAbove);
            var table = context.Layer.ReversibleCodes && context.IsPartitioned ? Mpeg4Codes.ReversibleIntra : Mpeg4Codes.Intra;
            position = Mpeg4BlockReader.ReadEvents(ref bits, table, table == Mpeg4Codes.ReversibleIntra, Mpeg4Scaling.Identity, scan, levels, position);
        }

        if (!useConstantCode)
        {
            levels[0] = Mpeg4IntraPrediction.ApplyConstant(context, block, predicted, levels[0]);
            position = Math.Max(position, 0);
        }

        Mpeg4IntraPrediction.PredictDetailCoefficients(context, block, fromAbove, levels);
        macroblock.LastPositions[block] = macroblock.PredictsCoefficients ? Mpeg4Constants.BlockLength - 1 : position;
    }

    /// <summary>Reads one coded block of an inter macroblock.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <exception cref="InvalidDataException">The block is not valid.</exception>
    internal static void ReadInterBlock(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int block)
    {
        var macroblock = context.Macroblock;
        var levels = macroblock.Blocks.AsSpan(block * Mpeg4Constants.BlockLength, Mpeg4Constants.BlockLength);
        var scaling = context.Layer.UsesMatrices ? Mpeg4Scaling.Identity : Mpeg4Scaling.ForQuantiser(context.Quantiser);
        var reversible = context.Layer.ReversibleCodes && context.IsPartitioned;
        var table = reversible ? Mpeg4Codes.ReversibleInter : Mpeg4Codes.Inter;
        var scan = Mpeg4ScanOrders.Select(context.Header.AlternateVerticalScan, false, false);
        macroblock.LastPositions[block] = Mpeg4BlockReader.ReadEvents(ref bits, table, reversible, scaling, scan, levels, -1);
    }

    /// <summary>Turns the levels of the blocks into coefficients and reports which inter blocks are coded.</summary>
    /// <param name="context">The picture state.</param>
    /// <returns>A bit for each inter block that has coefficients, with the first block in bit 0; all blocks for an intra macroblock.</returns>
    internal static int Dequantise(Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        var matrices = context.Layer.UsesMatrices;
        var coded = 0;
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            var levels = macroblock.Blocks.AsSpan(block * Mpeg4Constants.BlockLength, Mpeg4Constants.BlockLength);
            if (macroblock.IsIntra)
            {
                var scale = block < Mpeg4Constants.LuminanceBlocks ? context.LumaAverageScale : context.ChromaAverageScale;
                Mpeg4Dequantiser.Intra(levels, context.Quantiser, scale, matrices ? context.Layer.IntraMatrix : default);
                coded |= 1 << block;
            }
            else if (macroblock.LastPositions[block] >= 0)
            {
                if (matrices)
                {
                    Mpeg4Dequantiser.InterMatrix(levels, context.Quantiser, context.Layer.InterMatrix);
                }

                coded |= 1 << block;
            }
        }

        return coded;
    }

    /// <summary>Recovers the quantised constant coefficient that an earlier partition stored.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <param name="fromAbove">Receives whether the block predicted from above.</param>
    /// <returns>The quantised constant coefficient.</returns>
    private static int ReadStoredConstant(Mpeg4PictureContext context, int block, out bool fromAbove)
    {
        var index = context.Intra.BlockIndex(block, context.Column, context.Row);
        var scale = block < Mpeg4Constants.LuminanceBlocks ? context.LumaAverageScale : context.ChromaAverageScale;
        fromAbove = (context.Macroblock.PredictionDirections & (1 << (Mpeg4Constants.BlocksPerMacroblock - 1 - block))) != 0;
        return (context.Intra.GetConstant(index) + (scale >> 1)) / scale;
    }
}
