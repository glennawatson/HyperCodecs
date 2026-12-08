// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Works out the boundary filtering strength between two blocks (clause 8.7.2.1 of ITU-T H.264).</summary>
internal static class H264FullStrength
{
    /// <summary>The strength of a macroblock edge next to an intra macroblock.</summary>
    internal const int Strongest = 4;

    /// <summary>The strength of an edge next to an intra macroblock that is not a strong edge.</summary>
    internal const int Intra = 3;

    /// <summary>The strength of an edge next to a block with coefficients.</summary>
    internal const int Coefficients = 2;

    /// <summary>The strength of an edge between blocks with different motion.</summary>
    internal const int Motion = 1;

    /// <summary>The count three: a triple weight, or a shift or distance of three.</summary>
    private const int Thrice = 3;

    /// <summary>The difference of motion vectors in quarter frame samples from which an edge is filtered.</summary>
    private const int FrameLimit = 4;

    /// <summary>The difference of vertical motion vectors in quarter field samples from which an edge is filtered.</summary>
    private const int FieldLimit = 2;

    /// <summary>Works out the strength of the edge between two 4x4 blocks.</summary>
    /// <param name="picture">The picture the blocks are in.</param>
    /// <param name="before">The address of the macroblock of the block before the edge.</param>
    /// <param name="beforeBlock">The raster index of the block before the edge.</param>
    /// <param name="after">The address of the macroblock of the block after the edge.</param>
    /// <param name="afterBlock">The raster index of the block after the edge.</param>
    /// <param name="flags">What kind of edge it is.</param>
    /// <returns>The strength from 0 to 4.</returns>
    internal static int Of(H264FullPicture picture, int before, int beforeBlock, int after, int afterBlock, H264FullEdgeFlags flags)
    {
        if (picture.Kind[before].IsIntra() || picture.Kind[after].IsIntra() || IsSwitching(picture, before) || IsSwitching(picture, after))
        {
            return IntraStrength(picture, before, after, flags);
        }

        if (((picture.NonZeroBlocks[before] >> beforeBlock) & 1) != 0 || ((picture.NonZeroBlocks[after] >> afterBlock) & 1) != 0)
        {
            return Coefficients;
        }

        if (flags.Mixed)
        {
            return Motion;
        }

        return MotionDiffers(picture, MotionOf(picture, before, beforeBlock), MotionOf(picture, after, afterBlock), flags.FieldMode ? FieldLimit : FrameLimit) ? Motion : 0;
    }

    /// <summary>Checks whether the motion of two blocks that both use two lists, and refer to the same pictures, differs.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="before">The motion of the block before the edge.</param>
    /// <param name="after">The motion of the block after the edge.</param>
    /// <param name="verticalLimit">The vertical difference from which the vectors differ.</param>
    /// <returns>Whether the motion differs.</returns>
    internal static bool TwoListsDiffer(H264FullPicture picture, H264FullBlockMotion before, H264FullBlockMotion after, int verticalLimit)
    {
        var straight = Far(picture, 0, before.VectorIndex, 0, after.VectorIndex, verticalLimit) || Far(picture, 1, before.VectorIndex, 1, after.VectorIndex, verticalLimit);
        var crossed = Far(picture, 0, before.VectorIndex, 1, after.VectorIndex, verticalLimit) || Far(picture, 1, before.VectorIndex, 0, after.VectorIndex, verticalLimit);
        if (before.First != before.Second)
        {
            return before.First == after.First ? straight : crossed;
        }

        return straight && crossed;
    }

    /// <summary>Checks whether two blocks that use two lists refer to the same two pictures, in the same lists or in crossed lists.</summary>
    /// <param name="before">The block before the edge.</param>
    /// <param name="after">The block after the edge.</param>
    /// <returns>Whether the pictures are the same.</returns>
    internal static bool HoldSamePictures(H264FullBlockMotion before, H264FullBlockMotion after) =>
        (before.First == after.First && before.Second == after.Second) || (before.First == after.Second && before.Second == after.First);

    /// <summary>Checks whether a macroblock is in a slice that switches pictures.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <returns>Whether the slice is an SP or SI slice.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsSwitching(H264FullPicture picture, int address) => picture.Slices[picture.SliceNumber[address]].IsSwitching;

    /// <summary>Works out the strength of an edge next to an intra macroblock.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="before">The address of the macroblock before the edge.</param>
    /// <param name="after">The address of the macroblock after the edge.</param>
    /// <param name="flags">What kind of edge it is.</param>
    /// <returns>4 or 3.</returns>
    private static int IntraStrength(H264FullPicture picture, int before, int after, H264FullEdgeFlags flags)
    {
        if (!flags.MacroblockEdge)
        {
            return Intra;
        }

        var framePicture = picture.Structure == H264FullStructure.Frame;
        var bothFrame = framePicture && (!picture.MacroblockAdaptiveFrameField || (!picture.FieldMacroblock[before] && !picture.FieldMacroblock[after]));
        return bothFrame || ((picture.MacroblockAdaptiveFrameField || !framePicture) && flags.Vertical) ? Strongest : Intra;
    }

    /// <summary>Gathers what the filter compares about the motion of a block.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="block">The raster index of the 4x4 block.</param>
    /// <returns>The motion.</returns>
    private static H264FullBlockMotion MotionOf(H264FullPicture picture, int address, int block)
    {
        var quarter = (address * H264FullPicture.QuartersPerMacroblock) + (((block >> 3) << 1) | ((block & Thrice) >> 1));
        var first = picture.ReferenceIndices[0][quarter] >= 0 ? picture.ReferencePictures[0][quarter] : -1;
        var second = picture.ReferenceIndices[1][quarter] >= 0 ? picture.ReferencePictures[1][quarter] : -1;
        return new(first, second, (address * H264FullPicture.VectorsPerMacroblock) + (block << 1));
    }

    /// <summary>Checks whether the motion of two blocks differs enough for the edge between them to be filtered.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="before">The motion of the block before the edge.</param>
    /// <param name="after">The motion of the block after the edge.</param>
    /// <param name="verticalLimit">The vertical difference from which the vectors differ.</param>
    /// <returns>Whether the motion differs.</returns>
    private static bool MotionDiffers(H264FullPicture picture, H264FullBlockMotion before, H264FullBlockMotion after, int verticalLimit)
    {
        if (before.Count != after.Count)
        {
            return true;
        }

        if (before.Count == 1)
        {
            return before.Only != after.Only || Far(picture, before.OnlyList, before.VectorIndex, after.OnlyList, after.VectorIndex, verticalLimit);
        }

        if (!HoldSamePictures(before, after))
        {
            return true;
        }

        return TwoListsDiffer(picture, before, after, verticalLimit);
    }

    /// <summary>Checks whether two motion vectors are far apart.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="firstList">The list of the first vector.</param>
    /// <param name="firstVector">The index of the first vector.</param>
    /// <param name="secondList">The list of the second vector.</param>
    /// <param name="secondVector">The index of the second vector.</param>
    /// <param name="verticalLimit">The vertical difference from which the vectors are far apart.</param>
    /// <returns>Whether they are far apart.</returns>
    private static bool Far(H264FullPicture picture, int firstList, int firstVector, int secondList, int secondVector, int verticalLimit) =>
        Math.Abs(picture.Vectors[firstList][firstVector] - picture.Vectors[secondList][secondVector]) >= FrameLimit
        || Math.Abs(picture.Vectors[firstList][firstVector + 1] - picture.Vectors[secondList][secondVector + 1]) >= verticalLimit;
}
