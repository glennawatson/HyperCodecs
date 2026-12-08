// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reads the prediction part of an inter macroblock: its partitions, reference indices and motion vectors (clause 7.3.5.1 and 7.3.5.2 of ITU-T H.264).</summary>
internal static class H264FullInterParser
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The first mb_type of a P slice that has four 8x8 blocks.</summary>
    private const int FirstPredicted8x8 = 3;

    /// <summary>The mb_type of a P slice that has four 8x8 blocks and no reference indices.</summary>
    private const int PredictedReferenceZero = 4;

    /// <summary>The largest sub_mb_type of a P slice.</summary>
    private const int MaxPredictedSubType = 3;

    /// <summary>The largest sub_mb_type of a B slice.</summary>
    private const int MaxBidirectionalSubType = 12;

    /// <summary>The prediction mode of a partition that uses list 0 only.</summary>
    private const int List0Only = 1;

    /// <summary>The bits that mark all four quarters.</summary>
    private const int AllQuarters = 0xF;

    /// <summary>The half of a macroblock or of an 8x8 block.</summary>
    private const int Half = 8;

    /// <summary>The quarter of a macroblock or the half of an 8x8 block.</summary>
    private const int Quarter = 4;

    /// <summary>Reads the prediction part of an inter macroblock and works out its motion.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="type">The macroblock type in the numbering of the slice type, from 0.</param>
    /// <returns>Whether every 8x8 block can be predicted as a whole: no block has partitions smaller than 8x8.</returns>
    internal static bool Parse(H264FullSlice slice, int type)
    {
        var macroblock = slice.Macroblock;
        if (slice.IsBidirectional && type == H264BTypes.Direct16x16)
        {
            macroblock.Kind = H264FullKind.Direct16x16;
            slice.Picture.DirectBlocks[macroblock.Address] = AllQuarters;
            H264FullDirect.Derive(slice, AllQuarters);
            return slice.SequenceParameterSet.Direct8x8Inference;
        }

        var wholeBlocks = true;
        var isEightByEight = slice.IsBidirectional ? type == H264BTypes.Partitions8x8 : type >= FirstPredicted8x8;
        if (isEightByEight)
        {
            wholeBlocks = BuildSubPartitions(slice);
        }
        else
        {
            BuildPartitions(slice, type);
        }

        ReadReferences(slice, type, isEightByEight);
        ReadVectors(slice);
        return wholeBlocks;
    }

    /// <summary>Builds the partitions of a macroblock type that has one or two partitions.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="type">The macroblock type.</param>
    private static void BuildPartitions(H264FullSlice slice, int type)
    {
        var macroblock = slice.Macroblock;
        var shape = slice.IsBidirectional ? H264BTypes.ShapeOf(type) : type;
        var count = shape == H264BTypes.Shape16x16 ? 1 : Twice;
        macroblock.PartitionCount = count;
        for (var index = 0; index < count; index++)
        {
            var width = shape == H264BTypes.Shape8x16 ? Half : H264FullTables.MacroblockSize;
            var height = shape == H264BTypes.Shape16x8 ? Half : H264FullTables.MacroblockSize;
            macroblock.PartitionX[index] = shape == H264BTypes.Shape8x16 ? index * Half : 0;
            macroblock.PartitionY[index] = shape == H264BTypes.Shape16x8 ? index * Half : 0;
            macroblock.PartitionWidth[index] = width;
            macroblock.PartitionHeight[index] = height;
            macroblock.PartitionLists[index] = slice.IsBidirectional ? H264BTypes.ModeOf(type, index) : List0Only;
            macroblock.PartitionQuarter[index] = ((macroblock.PartitionY[index] >> 3) << 1) + (macroblock.PartitionX[index] >> 3);
            macroblock.PartitionShape[index] = shape;
        }
    }

    /// <summary>Reads the sub-macroblock types and builds the partitions of a macroblock of four 8x8 blocks.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>Whether every 8x8 block is predicted as a whole.</returns>
    /// <exception cref="InvalidDataException">A sub-macroblock type is not valid.</exception>
    private static bool BuildSubPartitions(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var directQuarters = 0;
        var wholeBlocks = true;
        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            var subType = ReadSubType(slice);
            macroblock.SubTypes[quarter] = subType;
            if (slice.IsBidirectional && subType == H264BTypes.SubDirect)
            {
                directQuarters |= 1 << quarter;
                wholeBlocks &= slice.SequenceParameterSet.Direct8x8Inference;
            }
            else
            {
                wholeBlocks &= (slice.IsBidirectional ? H264BTypes.SubShapeOf(subType) : subType) == 0;
            }
        }

        slice.Picture.DirectBlocks[macroblock.Address] = (byte)directQuarters;
        macroblock.PartitionCount = 0;
        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            AddQuarter(slice, quarter);
        }

        if (directQuarters != 0)
        {
            H264FullDirect.Derive(slice, directQuarters);
            Array.Clear(macroblock.MotionDone);
        }

        return wholeBlocks;
    }

    /// <summary>Reads the type of one sub-macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The sub-macroblock type.</returns>
    /// <exception cref="InvalidDataException">The type is not valid.</exception>
    private static int ReadSubType(H264FullSlice slice)
    {
        var subType = slice.Entropy.ReadSubMacroblockType(slice);
        if (subType > (slice.IsBidirectional ? MaxBidirectionalSubType : MaxPredictedSubType))
        {
            throw new InvalidDataException("An H.264 sub-macroblock type is not valid.");
        }

        return subType;
    }

    /// <summary>Adds the partitions of one 8x8 block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="quarter">The 8x8 block.</param>
    private static void AddQuarter(H264FullSlice slice, int quarter)
    {
        var macroblock = slice.Macroblock;
        var subType = macroblock.SubTypes[quarter];
        var baseX = (quarter & 1) * Half;
        var baseY = (quarter >> 1) * Half;
        var lists = slice.IsBidirectional ? H264BTypes.SubModeOf(subType) : List0Only;
        var shape = slice.IsBidirectional ? H264BTypes.SubShapeOf(subType) : subType;
        if (slice.IsBidirectional && subType == H264BTypes.SubDirect)
        {
            AddPartition(macroblock, baseX, baseY, Half, Half, 0, quarter);
            return;
        }

        var width = shape is 0 or 1 ? Half : Quarter;
        var height = shape is 0 or Twice ? Half : Quarter;
        AddSubBlocks(macroblock, baseX, baseY, width, height, lists, quarter);
    }

    /// <summary>Adds the partitions that fill an 8x8 block.</summary>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="baseX">The column of the 8x8 block.</param>
    /// <param name="baseY">The row of the 8x8 block.</param>
    /// <param name="width">The width of each partition.</param>
    /// <param name="height">The height of each partition.</param>
    /// <param name="lists">The lists the partitions use.</param>
    /// <param name="quarter">The 8x8 block.</param>
    private static void AddSubBlocks(H264FullMacroblock macroblock, int baseX, int baseY, int width, int height, int lists, int quarter)
    {
        for (var y = 0; y < Half; y += height)
        {
            for (var x = 0; x < Half; x += width)
            {
                AddPartition(macroblock, baseX + x, baseY + y, width, height, lists, quarter);
            }
        }
    }

    /// <summary>Adds one partition to the macroblock.</summary>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="lists">The lists the partition uses.</param>
    /// <param name="quarter">The 8x8 block the partition lies in.</param>
    private static void AddPartition(H264FullMacroblock macroblock, int x, int y, int width, int height, int lists, int quarter)
    {
        var index = macroblock.PartitionCount++;
        macroblock.PartitionX[index] = x;
        macroblock.PartitionY[index] = y;
        macroblock.PartitionWidth[index] = width;
        macroblock.PartitionHeight[index] = height;
        macroblock.PartitionLists[index] = lists;
        macroblock.PartitionQuarter[index] = quarter;
        macroblock.PartitionShape[index] = H264FullMotion.ShapeOther;
    }

    /// <summary>Reads the reference indices of every partition, list 0 first.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="type">The macroblock type.</param>
    /// <param name="isEightByEight">Whether the macroblock has four 8x8 blocks.</param>
    private static void ReadReferences(H264FullSlice slice, int type, bool isEightByEight)
    {
        var macroblock = slice.Macroblock;
        for (var list = 0; list < H264FullSlice.ListCount; list++)
        {
            var maximum = slice.ReferenceCount(list) - 1;
            var previousQuarter = -1;
            for (var partition = 0; partition < macroblock.PartitionCount; partition++)
            {
                var quarter = macroblock.PartitionQuarter[partition];
                if (isEightByEight && quarter == previousQuarter)
                {
                    continue;
                }

                previousQuarter = quarter;
                var uses = ((macroblock.PartitionLists[partition] >> list) & 1) != 0;
                var reference = -1;
                if (uses)
                {
                    reference = ReadReference(slice, type, list, partition, maximum);
                }

                StoreReferences(slice, list, partition, isEightByEight, reference);
            }
        }
    }

    /// <summary>Reads one reference index, or gives 0 when the macroblock type does not code it.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="type">The macroblock type.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="maximum">The largest allowed reference index.</param>
    /// <returns>The reference index.</returns>
    /// <exception cref="InvalidDataException">The index is not valid.</exception>
    private static int ReadReference(H264FullSlice slice, int type, int list, int partition, int maximum)
    {
        if (maximum <= 0 || (!slice.IsBidirectional && type == PredictedReferenceZero))
        {
            return 0;
        }

        var macroblock = slice.Macroblock;
        var value = slice.Entropy.ReadReferenceIndex(slice, list, macroblock.PartitionX[partition], macroblock.PartitionY[partition], maximum);
        if (value < 0 || value > maximum)
        {
            throw new InvalidDataException("An H.264 reference index is not valid.");
        }

        return value;
    }

    /// <summary>Stores a reference index for the quarters its partition covers.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="isEightByEight">Whether the macroblock has four 8x8 blocks.</param>
    /// <param name="reference">The reference index, or -1.</param>
    private static void StoreReferences(H264FullSlice slice, int list, int partition, bool isEightByEight, int reference)
    {
        var macroblock = slice.Macroblock;
        if (isEightByEight)
        {
            if (macroblock.PartitionLists[partition] != 0)
            {
                H264FullMotion.StoreReference(slice, list, macroblock.PartitionQuarter[partition], reference);
            }

            return;
        }

        var x = macroblock.PartitionX[partition];
        var y = macroblock.PartitionY[partition];
        for (var row = y >> 3; row <= (y + macroblock.PartitionHeight[partition] - 1) >> 3; row++)
        {
            for (var column = x >> 3; column <= (x + macroblock.PartitionWidth[partition] - 1) >> 3; column++)
            {
                H264FullMotion.StoreReference(slice, list, (row << 1) + column, reference);
            }
        }
    }

    /// <summary>Reads the motion vector differences of every partition and works out the motion vectors, list 0 first.</summary>
    /// <param name="slice">The slice.</param>
    private static void ReadVectors(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        for (var list = 0; list < H264FullSlice.ListCount; list++)
        {
            macroblock.MotionDone[list] = 0;
            for (var partition = 0; partition < macroblock.PartitionCount; partition++)
            {
                ReadPartitionVector(slice, list, partition);
            }
        }
    }

    /// <summary>Reads the motion vector difference of a partition for a list and stores the motion vector.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="partition">The partition.</param>
    private static void ReadPartitionVector(H264FullSlice slice, int list, int partition)
    {
        var macroblock = slice.Macroblock;
        var lists = macroblock.PartitionLists[partition];
        var x = macroblock.PartitionX[partition];
        var y = macroblock.PartitionY[partition];
        var width = macroblock.PartitionWidth[partition];
        var area = new H264FullArea(x, y, width, macroblock.PartitionHeight[partition]);
        if (lists == 0)
        {
            H264FullMotion.MarkDone(slice, list, area);
            return;
        }

        if (((lists >> list) & 1) == 0)
        {
            H264FullMotion.Store(slice, list, area, default, default);
            return;
        }

        var reference = slice.Picture.ReferenceIndices[list][(macroblock.Address * H264FullPicture.QuartersPerMacroblock) + macroblock.PartitionQuarter[partition]];
        var differenceX = slice.Entropy.ReadMotionVectorDifference(slice, list, x, y, 0);
        var differenceY = slice.Entropy.ReadMotionVectorDifference(slice, list, x, y, 1);
        var predicted = H264FullMotion.Predict(slice, list, x, y, width, macroblock.PartitionShape[partition], reference);
        H264FullMotion.Store(slice, list, area, new(predicted.X + differenceX, predicted.Y + differenceY), new(differenceX, differenceY));
    }
}
