// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Video.Vp9;

/// <summary>Reads section 6.4.3 block partitions and updates the neighboring partition contexts.</summary>
internal static class Vp9Partitions
{
    /// <summary>The right shift of a 64x64 partition context.</summary>
    private const int SuperblockShift = 3;

    /// <summary>The unset partition vector before shifting by a subpartition's size.</summary>
    private const int AllSmaller = 0xF;

    /// <summary>The number of neighbor contexts at one square size.</summary>
    private const int ContextsPerSize = 4;

    /// <summary>The number of branch probabilities per partition context.</summary>
    private const int Branches = Vp9IntraTables.PartitionNodes;

    /// <summary>Reads one square partition and reconstructs its descendants.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="context">The tile reconstruction state.</param>
    /// <param name="row">The top mode-info cell.</param>
    /// <param name="column">The left mode-info cell.</param>
    /// <param name="side">The parent square side in cells.</param>
    internal static void Decode(scoped ref Vp9BoolReader reader, scoped Vp9TileContext context, int row, int column, int side)
    {
        var picture = context.Picture;
        if (row >= picture.Rows || column >= picture.Columns)
        {
            return;
        }

        var half = side >> 1;
        var hasRows = row + half < picture.Rows;
        var hasColumns = column + half < picture.Columns;
        var shift = BitOperations.Log2((uint)side);
        var above = picture.Above.Partitions.Slice(column, side);
        var left = picture.Left.Partitions.Slice(row & (Vp9Picture.SuperblockSide - 1), side);
        var mask = 1 << (SuperblockShift - shift);
        var model = (shift * ContextsPerSize) + ContextBit(above, mask) + (ContextBit(left, mask) << 1);
        var partition = ReadPartition(ref reader, model, hasRows, hasColumns);
        DecodeChildren(ref reader, context, new(row, column, side, side), partition, hasRows, hasColumns);
        UpdateContexts(above, left, shift, partition);
    }

    /// <summary>Finds whether any neighboring cell carries the selected partition flag.</summary>
    /// <param name="cells">The neighboring cells.</param>
    /// <param name="mask">The flag to test.</param>
    /// <returns>One when the flag is present, otherwise zero.</returns>
    private static int ContextBit(ReadOnlySpan<byte> cells, int mask)
    {
        var combined = 0;
        foreach (var cell in cells)
        {
            combined |= cell;
        }

        return (combined & mask) == 0 ? 0 : 1;
    }

    /// <summary>Chooses the partition tree permitted by the right and bottom image edges.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="model">The probability row selected by the neighbors.</param>
    /// <param name="hasRows">Whether a lower block starts inside the frame.</param>
    /// <param name="hasColumns">Whether a right block starts inside the frame.</param>
    /// <returns>The selected partition shape.</returns>
    private static Vp9Partition ReadPartition(scoped ref Vp9BoolReader reader, int model, bool hasRows, bool hasColumns)
    {
        var probabilities = Vp9IntraTables.Partition.Slice(model * Branches, Branches);
        if (hasRows && hasColumns)
        {
            return (Vp9Partition)reader.ReadTree(Vp9IntraTables.PartitionTree, probabilities);
        }

        if (hasColumns)
        {
            return reader.Read(probabilities[(int)Vp9Partition.Horizontal]) ? Vp9Partition.Split : Vp9Partition.Horizontal;
        }

        return !hasRows || reader.Read(probabilities[(int)Vp9Partition.Vertical]) ? Vp9Partition.Split : Vp9Partition.Vertical;
    }

    /// <summary>Decodes the split descendants or directly reconstructs the smaller rectangles.</summary>
    /// <param name="reader">The tile entropy stream.</param>
    /// <param name="context">The tile reconstruction state.</param>
    /// <param name="block">The parent square.</param>
    /// <param name="partition">The selected subdivision.</param>
    /// <param name="hasRows">Whether a lower block starts inside the frame.</param>
    /// <param name="hasColumns">Whether a right block starts inside the frame.</param>
    private static void DecodeChildren(
        scoped ref Vp9BoolReader reader,
        scoped Vp9TileContext context,
        Vp9Block block,
        Vp9Partition partition,
        bool hasRows,
        bool hasColumns)
    {
        if (block.Width == 1 || partition == Vp9Partition.None)
        {
            Vp9IntraBlocks.Decode(ref reader, context, block, partition);
            return;
        }

        var half = block.Width >> 1;
        var (row, column, _, _) = block;
        switch (partition)
        {
            case Vp9Partition.Horizontal:
            {
                Vp9IntraBlocks.Decode(ref reader, context, block with { Height = half }, Vp9Partition.None);
                if (hasRows)
                {
                    Vp9IntraBlocks.Decode(ref reader, context, new(row + half, column, block.Width, half), Vp9Partition.None);
                }

                break;
            }

            case Vp9Partition.Vertical:
            {
                Vp9IntraBlocks.Decode(ref reader, context, block with { Width = half }, Vp9Partition.None);
                if (hasColumns)
                {
                    Vp9IntraBlocks.Decode(ref reader, context, new(row, column + half, half, block.Height), Vp9Partition.None);
                }

                break;
            }

            default:
            {
                Decode(ref reader, context, row, column, half);
                Decode(ref reader, context, row, column + half, half);
                Decode(ref reader, context, row + half, column, half);
                Decode(ref reader, context, row + half, column + half, half);
                break;
            }
        }
    }

    /// <summary>Stores the newly decoded subpartition's edge widths and heights.</summary>
    /// <param name="above">The partition contexts along the lower edge.</param>
    /// <param name="left">The partition contexts along the right edge.</param>
    /// <param name="shift">The base-two logarithm of the square size in cells.</param>
    /// <param name="partition">The selected subdivision.</param>
    private static void UpdateContexts(Span<byte> above, Span<byte> left, int shift, Vp9Partition partition)
    {
        if (shift != 0 && partition == Vp9Partition.Split)
        {
            return;
        }

        var widthShift = partition is Vp9Partition.Vertical or Vp9Partition.Split ? shift : shift + 1;
        var heightShift = partition is Vp9Partition.Horizontal or Vp9Partition.Split ? shift : shift + 1;
        above.Fill((byte)(AllSmaller >> widthShift));
        left.Fill((byte)(AllSmaller >> heightShift));
    }
}
