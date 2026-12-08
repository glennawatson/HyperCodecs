// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Predicts motion vectors from the neighbouring blocks (clause 8.4.1.3 of ITU-T H.264). Positions are in 4x4 blocks from the macroblock's top left corner.</summary>
[DebuggerDisplay("H264MotionPrediction: mask {DecodedMask}")]
internal sealed class H264MotionPrediction
{
    /// <summary>The shape of a partition that has no directional rule.</summary>
    internal const int Plain = 0;

    /// <summary>The upper partition of a 16x8 macroblock.</summary>
    internal const int Upper16x8 = 1;

    /// <summary>The lower partition of a 16x8 macroblock.</summary>
    internal const int Lower16x8 = 2;

    /// <summary>The left partition of an 8x16 macroblock.</summary>
    internal const int Left8x16 = 3;

    /// <summary>The right partition of an 8x16 macroblock.</summary>
    internal const int Right8x16 = 4;

    /// <summary>The 4x4 blocks along a macroblock side.</summary>
    private const int Side = 4;

    /// <summary>The mask that wraps a block position into the neighbouring macroblock.</summary>
    private const int SideMask = 3;

    /// <summary>The 4x4 blocks along an 8x8 partition.</summary>
    private const int Half = 2;

    /// <summary>The picture being decoded.</summary>
    private H264Picture? _picture;

    /// <summary>The macroblock being decoded.</summary>
    private H264CurrentMacroblock? _macroblock;

    /// <summary>The number of the slice.</summary>
    private int _slice;

    /// <summary>The motion of the reference list the vectors are predicted for.</summary>
    private H264MotionField? _field;

    /// <summary>Gets which 4x4 blocks of the macroblock have motion already, one bit per block in raster order.</summary>
    internal int DecodedMask { get; private set; }

    /// <summary>Gets the neighbour that is not available.</summary>
    private static H264MotionNeighbour Missing { get; } = new(false, -1, 0, 0);

    /// <summary>Gets the motion of the reference list the vectors are predicted for.</summary>
    private H264MotionField Field => RequiredState.Value(_field);

    /// <summary>Gets the macroblock being decoded.</summary>
    private H264CurrentMacroblock Macroblock => RequiredState.Value(_macroblock);

    /// <summary>Gets the picture being decoded.</summary>
    private H264Picture Picture => RequiredState.Value(_picture);

    /// <summary>Points the predictor at a picture and slice, so one object serves every slice of a worker.</summary>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="macroblock">The macroblock being decoded, which the caller moves from one macroblock to the next.</param>
    /// <param name="slice">The number of the slice.</param>
    /// <param name="field">The motion of the reference list the vectors are predicted for.</param>
    internal void Bind(H264Picture picture, H264CurrentMacroblock macroblock, int slice, H264MotionField field)
    {
        _picture = picture;
        _macroblock = macroblock;
        _slice = slice;
        _field = field;
    }

    /// <summary>Starts a macroblock: none of its blocks has motion yet.</summary>
    internal void Begin() => DecodedMask = 0;

    /// <summary>Records that the blocks of a partition have motion, so the partitions after it can predict from them.</summary>
    /// <param name="partition">The partition.</param>
    internal void MarkDecoded(H264Partition partition)
    {
        for (var row = partition.Row; row < partition.Row + partition.Height; row++)
        {
            for (var column = partition.Column; column < partition.Column + partition.Width; column++)
            {
                DecodedMask |= 1 << ((row * Side) + column);
            }
        }
    }

    /// <summary>Finds the macroblock that holds the block at a position, whether or not the block has been decoded yet.</summary>
    /// <param name="column">The block's column relative to the current macroblock, from -1 to 3.</param>
    /// <param name="row">The block's row relative to the current macroblock, from -1 to 3.</param>
    /// <returns>The macroblock's address (the current macroblock for a block inside it), or -1 when the block is outside the picture or the slice.</returns>
    internal int MacroblockAt(int column, int row)
    {
        var shiftX = ColumnShift(column);
        var shiftY = row < 0 ? -1 : 0;
        return shiftX == 0 && shiftY == 0 ? Macroblock.Address : OutsideAddress(shiftX, shiftY);
    }

    /// <summary>Gets the reference indices of the neighbours a whole macroblock has to its left, above, and above and to the right (or above and to the left), for spatial direct prediction.</summary>
    /// <returns>The three reference indices, each -1 when the neighbour is missing or does not use the list.</returns>
    internal H264ReferenceTriple NeighbourReferences()
    {
        var left = Neighbour(-1, 0);
        var above = Neighbour(0, -1);
        var upperDiagonal = Neighbour(Side, -1);
        if (!upperDiagonal.Available)
        {
            upperDiagonal = Neighbour(-1, -1);
        }

        return new(left.ReferenceIndex, above.ReferenceIndex, upperDiagonal.ReferenceIndex);
    }

    /// <summary>Predicts the motion vector of a partition.</summary>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The partition's reference index.</param>
    /// <returns>The predicted vector.</returns>
    internal MotionVector Predict(H264Partition partition, int referenceIndex)
    {
        var left = Neighbour(partition.Column - 1, partition.Row);
        var above = Neighbour(partition.Column, partition.Row - 1);
        var upperDiagonal = Neighbour(partition.Column + partition.Width, partition.Row - 1);
        if (!upperDiagonal.Available)
        {
            upperDiagonal = Neighbour(partition.Column - 1, partition.Row - 1);
        }

        if (!above.Available && !upperDiagonal.Available && left.Available)
        {
            above = left;
            upperDiagonal = left;
        }

        var directional = Directional(left, above, upperDiagonal, referenceIndex, partition.Shape);
        return directional ?? Combine(left, above, upperDiagonal, referenceIndex);
    }

    /// <summary>Predicts the motion vector of a P_Skip macroblock (clause 8.4.1.1).</summary>
    /// <returns>The vector.</returns>
    internal MotionVector Skip()
    {
        var left = Neighbour(-1, 0);
        var above = Neighbour(0, -1);
        var zero = !left.Available || !above.Available || IsZeroOnFirst(left) || IsZeroOnFirst(above);
        return zero ? default : Predict(new(0, 0, Side, Side, Plain), 0);
    }

    /// <summary>Tells whether a neighbour uses the first reference with no motion.</summary>
    /// <param name="neighbour">The neighbour.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    private static bool IsZeroOnFirst(H264MotionNeighbour neighbour) => neighbour.ReferenceIndex == 0 && neighbour.X == 0 && neighbour.Y == 0;

    /// <summary>Applies the rules that pick one neighbour's vector for 16x8 and 8x16 partitions.</summary>
    /// <param name="left">The neighbour to the left.</param>
    /// <param name="above">The neighbour above.</param>
    /// <param name="upperDiagonal">The neighbour above and to the right, or above and to the left.</param>
    /// <param name="referenceIndex">The partition's reference index.</param>
    /// <param name="shape">The partition's shape.</param>
    /// <returns>The vector, or <see langword="null"/> when no rule applies.</returns>
    private static MotionVector? Directional(H264MotionNeighbour left, H264MotionNeighbour above, H264MotionNeighbour upperDiagonal, int referenceIndex, int shape)
    {
        var chosen = shape switch
        {
            Upper16x8 => above,
            Lower16x8 or Left8x16 => left,
            Right8x16 => upperDiagonal,
            _ => Missing,
        };
        return shape != Plain && chosen.ReferenceIndex == referenceIndex ? new MotionVector(chosen.X, chosen.Y) : null;
    }

    /// <summary>Takes the one neighbour that uses the same reference, or the median of the three vectors.</summary>
    /// <param name="left">The neighbour to the left.</param>
    /// <param name="above">The neighbour above.</param>
    /// <param name="upperDiagonal">The neighbour above and to the right, or above and to the left.</param>
    /// <param name="referenceIndex">The partition's reference index.</param>
    /// <returns>The vector.</returns>
    private static MotionVector Combine(H264MotionNeighbour left, H264MotionNeighbour above, H264MotionNeighbour upperDiagonal, int referenceIndex)
    {
        var matches = (left.ReferenceIndex == referenceIndex ? 1 : 0)
            + (above.ReferenceIndex == referenceIndex ? 1 : 0)
            + (upperDiagonal.ReferenceIndex == referenceIndex ? 1 : 0);
        if (matches != 1)
        {
            return new(Median(left.X, above.X, upperDiagonal.X), Median(left.Y, above.Y, upperDiagonal.Y));
        }

        var chosen = upperDiagonal;
        if (left.ReferenceIndex == referenceIndex)
        {
            chosen = left;
        }
        else if (above.ReferenceIndex == referenceIndex)
        {
            chosen = above;
        }

        return new(chosen.X, chosen.Y);
    }

    /// <summary>Finds which macroblock a block column falls in relative to the current one.</summary>
    /// <param name="column">The block column, from -1 to 4.</param>
    /// <returns>-1 for the macroblock to the left, 1 for the one to the right, otherwise 0.</returns>
    private static int ColumnShift(int column)
    {
        if (column < 0)
        {
            return -1;
        }

        return column >= Side ? 1 : 0;
    }

    /// <summary>Takes the middle of three values.</summary>
    /// <param name="firstComponent">The first value.</param>
    /// <param name="secondComponent">The second value.</param>
    /// <param name="thirdComponent">The third value.</param>
    /// <returns>The median.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Median(int firstComponent, int secondComponent, int thirdComponent) =>
        Math.Max(Math.Min(firstComponent, secondComponent), Math.Min(Math.Max(firstComponent, secondComponent), thirdComponent));

    /// <summary>Looks at the block at a position relative to the current macroblock.</summary>
    /// <param name="column">The block's column, from -1 to 4.</param>
    /// <param name="row">The block's row, from -1 to 3.</param>
    /// <returns>What the block holds, or a neighbour marked unavailable.</returns>
    private H264MotionNeighbour Neighbour(int column, int row)
    {
        var address = AddressOf(column, row);
        if (address < 0)
        {
            return Missing;
        }

        var blockColumn = (column + Side) & SideMask;
        var blockRow = (row + Side) & SideMask;
        var group = ((blockRow >> 1) * Half) + (blockColumn >> 1);
        var index = (address * H264Picture.BlocksPerMacroblock) + (blockRow * Side) + blockColumn;
        return new(true, Field.ReferenceIndex[(address * H264Picture.GroupsPerMacroblock) + group], Field.MotionVectorX[index], Field.MotionVectorY[index]);
    }

    /// <summary>Finds the macroblock that holds the block at a position, if it is available.</summary>
    /// <param name="column">The block's column relative to the current macroblock.</param>
    /// <param name="row">The block's row relative to the current macroblock.</param>
    /// <returns>The macroblock's address, or -1 when the block is outside the picture or the slice, or not decoded yet.</returns>
    private int AddressOf(int column, int row)
    {
        var shiftX = ColumnShift(column);
        var shiftY = row < 0 ? -1 : 0;
        if (shiftX == 0 && shiftY == 0)
        {
            return ((DecodedMask >> ((row * Side) + column)) & 1) != 0 ? Macroblock.Address : -1;
        }

        return OutsideAddress(shiftX, shiftY);
    }

    /// <summary>Finds a neighbouring macroblock if it is available.</summary>
    /// <param name="shiftX">The column of the neighbour relative to the current macroblock: -1, 0 or 1.</param>
    /// <param name="shiftY">The row of the neighbour relative to the current macroblock: -1 or 0.</param>
    /// <returns>The macroblock's address, or -1 when it is outside the picture or the slice, or not decoded yet.</returns>
    private int OutsideAddress(int shiftX, int shiftY)
    {
        var x = Macroblock.X + shiftX;
        var y = Macroblock.Y + shiftY;

        // The macroblock to the right on the same row comes later in decoding order.
        if ((shiftX > 0 && shiftY == 0) || x < 0 || x >= Picture.MacroblockWidth || y < 0)
        {
            return -1;
        }

        var address = (y * Picture.MacroblockWidth) + x;
        return Picture.SliceOfMacroblock[address] == _slice ? address : -1;
    }
}
