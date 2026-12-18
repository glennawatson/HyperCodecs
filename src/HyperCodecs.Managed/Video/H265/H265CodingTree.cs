// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Reads the coding quadtree and the coding units in it (7.3.8.4 and 7.3.8.5).</summary>
internal static class H265CodingTree
{
    /// <summary>Reads one level of the coding quadtree, and the levels below it.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="originX">The column of the block's top-left luma sample.</param>
    /// <param name="originY">The row of the block's top-left luma sample.</param>
    /// <param name="log2CodingBlockSize">The base 2 logarithm of the block side.</param>
    /// <param name="depth">The quadtree depth.</param>
    internal static void Decode(ref CabacEngine engine, H265SliceContext context, int originX, int originY, int log2CodingBlockSize, int depth)
    {
        var sequenceParameterSet = context.SequenceParameterSet;
        var size = 1 << log2CodingBlockSize;
        var split = log2CodingBlockSize > sequenceParameterSet.Blocks.MinimumCodingBlockLog2;
        if (originX + size <= sequenceParameterSet.Width && originY + size <= sequenceParameterSet.Height && log2CodingBlockSize > sequenceParameterSet.Blocks.MinimumCodingBlockLog2)
        {
            split = ReadSplitFlag(ref engine, context, originX, originY, depth);
        }

        H265QuantizationGroup.Begin(context, originX, originY, log2CodingBlockSize);
        if (!split)
        {
            H265CodingUnits.Decode(ref engine, context, originX, originY, log2CodingBlockSize, depth);
            return;
        }

        var half = size >> 1;
        var splitX = originX + half;
        var splitY = originY + half;
        Decode(ref engine, context, originX, originY, log2CodingBlockSize - 1, depth + 1);
        if (splitX < sequenceParameterSet.Width)
        {
            Decode(ref engine, context, splitX, originY, log2CodingBlockSize - 1, depth + 1);
        }

        if (splitY < sequenceParameterSet.Height)
        {
            Decode(ref engine, context, originX, splitY, log2CodingBlockSize - 1, depth + 1);
        }

        if (splitX < sequenceParameterSet.Width && splitY < sequenceParameterSet.Height)
        {
            Decode(ref engine, context, splitX, splitY, log2CodingBlockSize - 1, depth + 1);
        }
    }

    /// <summary>Reads split_cu_flag, whose context depends on how deeply the left and upper blocks are split (Table 9-49).</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="originX">The column of the block.</param>
    /// <param name="originY">The row of the block.</param>
    /// <param name="depth">The quadtree depth of the block.</param>
    /// <returns>The flag.</returns>
    private static bool ReadSplitFlag(ref CabacEngine engine, H265SliceContext context, int originX, int originY, int depth)
    {
        var picture = context.Picture;
        var increment = 0;
        if (H265Availability.IsAvailable(context, originX, originY, originX - 1, originY) && picture.CodingTreeDepth[picture.GridIndex(originX - 1, originY)] > depth)
        {
            increment++;
        }

        if (H265Availability.IsAvailable(context, originX, originY, originX, originY - 1) && picture.CodingTreeDepth[picture.GridIndex(originX, originY - 1)] > depth)
        {
            increment++;
        }

        return engine.DecodeDecision(H265CabacContexts.SplitCodingUnit + increment) == 1;
    }
}
