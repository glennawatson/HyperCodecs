// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Tracks the quantisation groups: where the quantiser prediction starts again, and how the quantiser of a coding unit follows from it (8.6.1).</summary>
internal static class H265QuantizationGroup
{
    /// <summary>The range of the quantiser before the bit depth offset is added.</summary>
    private const int QuantiserRange = 52;

    /// <summary>The quantiser steps that each bit of bit depth above 8 adds.</summary>
    private const int QuantiserBitDepthScale = 6;

    /// <summary>The bit depth that has no quantiser offset.</summary>
    private const int BaseBitDepth = 8;

    /// <summary>Opens a new quantisation group when a quadtree block is big enough to start one.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="originX">The column of the block.</param>
    /// <param name="originY">The row of the block.</param>
    /// <param name="log2CodingBlockSize">The base 2 logarithm of the block side.</param>
    internal static void Begin(H265SliceContext context, int originX, int originY, int log2CodingBlockSize)
    {
        var codingTreeBlockLog2 = context.SequenceParameterSet.Blocks.CodingTreeBlockLog2;
        if (context.PictureParameterSet.Quantization.CodingUnitQuantiserDeltaEnabled && log2CodingBlockSize >= codingTreeBlockLog2
            - context.PictureParameterSet.Quantization.DifferenceCodingUnitQuantiserDeltaDepth)
        {
            context.IsCodingUnitQuantiserDeltaCoded = false;
            context.CodingUnitQuantiserDeltaValue = 0;
            context.PredictedQuantiserLuma = Predict(context, originX, originY);
            context.QuantiserLuma = Combine(context);
        }

        if (context.Header.Quantization.CodingUnitChromaQuantiserOffsetEnabled && log2CodingBlockSize >= codingTreeBlockLog2
            - context.PictureParameterSet.Range.DifferenceCodingUnitChromaQuantiserOffsetDepth)
        {
            context.IsCodingUnitChromaQuantiserOffsetCoded = false;
        }
    }

    /// <summary>Works out the quantiser of the current coding unit from the prediction and the coded change (8-283).</summary>
    /// <param name="context">The slice context.</param>
    /// <returns>The luma quantiser.</returns>
    internal static int Combine(H265SliceContext context)
    {
        var offset = QuantiserBitDepthScale * (context.SequenceParameterSet.BitDepthLuma - BaseBitDepth);
        return ((context.PredictedQuantiserLuma + context.CodingUnitQuantiserDeltaValue + QuantiserRange + (offset << 1)) % (QuantiserRange + offset)) - offset;
    }

    /// <summary>Predicts the quantiser of a quantisation group from the groups to its left and above in the same coding tree block (8-282).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="groupX">The column of the group.</param>
    /// <param name="groupY">The row of the group.</param>
    /// <returns>The predicted quantiser.</returns>
    private static int Predict(H265SliceContext context, int groupX, int groupY)
    {
        var picture = context.Picture;
        var mask = (1 << context.SequenceParameterSet.Blocks.CodingTreeBlockLog2) - 1;
        var previous = context.LastQuantiserLuma;
        var left = (groupX & mask) != 0 ? picture.QuantiserLuma[picture.GridIndex(groupX - 1, groupY)] : previous;
        var above = (groupY & mask) != 0 ? picture.QuantiserLuma[picture.GridIndex(groupX, groupY - 1)] : previous;
        return (left + above + 1) >> 1;
    }
}
