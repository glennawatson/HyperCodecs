// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Predicts motion vectors from the neighbouring partitions (clause 8.4.1.3 of ITU-T H.264) and stores the motion of macroblocks.</summary>
internal static class H264FullMotion
{
    /// <summary>The shape code of a partition that has no directional prediction.</summary>
    internal const int ShapeOther = 0;

    /// <summary>The shape code of a 16x8 partition.</summary>
    internal const int Shape16x8 = 1;

    /// <summary>The shape code of an 8x16 partition.</summary>
    internal const int Shape8x16 = 2;

    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The largest magnitude the stored difference of a motion vector can have.</summary>
    private const int MaxStoredDifference = 255;

    /// <summary>Gets the motion of the partition that holds a luma location near the current macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list, 0 or 1.</param>
    /// <param name="x">The column of the location relative to the macroblock.</param>
    /// <param name="y">The row of the location relative to the macroblock.</param>
    /// <returns>The motion, scaled to the units of the current macroblock.</returns>
    internal static H264FullNeighbourMotion Fetch(H264FullSlice slice, int list, int x, int y)
    {
        var location = H264FullNeighbours.Locate(slice, x, y, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize);
        if (!location.IsAvailable)
        {
            return H264FullNeighbourMotion.None;
        }

        var macroblock = slice.Macroblock;
        var block = ((location.Y >> 2) * H264FullTables.BlocksAcross) + (location.X >> 2);
        if (location.Address == macroblock.Address && ((macroblock.MotionDone[list] >> block) & 1) == 0)
        {
            return H264FullNeighbourMotion.None;
        }

        var picture = slice.Picture;
        var quarter = ((location.Y >> 3) << 1) + (location.X >> 3);
        var reference = picture.ReferenceIndices[list][(location.Address * H264FullPicture.QuartersPerMacroblock) + quarter];
        if (reference < 0)
        {
            return new(true, -1, 0, 0);
        }

        var index = (location.Address * H264FullPicture.VectorsPerMacroblock) + (block << 1);
        var vectorX = picture.Vectors[list][index];
        var vectorY = (int)picture.Vectors[list][index + 1];
        if (slice.MacroblockAdaptiveFrameField && picture.FieldMacroblock[location.Address] != macroblock.Field)
        {
            if (macroblock.Field)
            {
                vectorY /= Twice;
                reference *= Twice;
            }
            else
            {
                vectorY *= Twice;
                reference >>= 1;
            }
        }

        return new(true, reference, vectorX, vectorY);
    }

    /// <summary>Predicts the motion vector of a partition.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list, 0 or 1.</param>
    /// <param name="x">The column of the partition.</param>
    /// <param name="y">The row of the partition.</param>
    /// <param name="width">The width of the partition.</param>
    /// <param name="shape">One of <see cref="ShapeOther"/>, <see cref="Shape16x8"/> or <see cref="Shape8x16"/>.</param>
    /// <param name="reference">The reference index of the partition.</param>
    /// <returns>The prediction.</returns>
    internal static H264FullVector Predict(H264FullSlice slice, int list, int x, int y, int width, int shape, int reference)
    {
        var left = Fetch(slice, list, x - 1, y);
        var above = Fetch(slice, list, x, y - 1);
        var corner = Fetch(slice, list, x + width, y - 1);
        if (!corner.Available)
        {
            corner = Fetch(slice, list, x - 1, y - 1);
        }

        if (shape == Shape16x8)
        {
            var chosen = y == 0 ? above : left;
            if (chosen.Reference == reference)
            {
                return new(chosen.X, chosen.Y);
            }
        }
        else if (shape == Shape8x16)
        {
            var chosen = x == 0 ? left : corner;
            if (chosen.Reference == reference)
            {
                return new(chosen.X, chosen.Y);
            }
        }

        return Median(left, above, corner, reference);
    }

    /// <summary>Works out the motion vector of a P_Skip macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>The vector.</returns>
    internal static H264FullVector SkipVector(H264FullSlice slice)
    {
        var left = Fetch(slice, 0, -1, 0);
        var above = Fetch(slice, 0, 0, -1);
        return !left.Available || !above.Available || IsStill(left) || IsStill(above)
            ? new(0, 0)
            : Predict(slice, 0, 0, 0, H264FullTables.MacroblockSize, ShapeOther, 0);
    }

    /// <summary>Stores the motion of a rectangle of 4x4 blocks of the current macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="area">The rectangle in samples.</param>
    /// <param name="vector">The motion vector.</param>
    /// <param name="difference">The motion vector difference that was coded.</param>
    internal static void Store(H264FullSlice slice, int list, H264FullArea area, H264FullVector vector, H264FullVector difference)
    {
        var macroblock = slice.Macroblock;
        var picture = slice.Picture;
        var vectors = picture.Vectors[list];
        var differences = picture.VectorDifferences[list];
        var absoluteX = (byte)Math.Min(Math.Abs(difference.X), MaxStoredDifference);
        var absoluteY = (byte)Math.Min(Math.Abs(difference.Y), MaxStoredDifference);
        for (var row = area.Y >> 2; row < (area.Y + area.Height) >> 2; row++)
        {
            for (var column = area.X >> 2; column < (area.X + area.Width) >> 2; column++)
            {
                var block = (row * H264FullTables.BlocksAcross) + column;
                var index = (macroblock.Address * H264FullPicture.VectorsPerMacroblock) + (block << 1);
                vectors[index] = (short)vector.X;
                vectors[index + 1] = (short)vector.Y;
                differences[index] = absoluteX;
                differences[index + 1] = absoluteY;
                macroblock.MotionDone[list] |= 1 << block;
            }
        }
    }

    /// <summary>Marks a rectangle of 4x4 blocks of the current macroblock as having its motion decided, without changing the motion.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="area">The rectangle in samples.</param>
    internal static void MarkDone(H264FullSlice slice, int list, H264FullArea area)
    {
        var macroblock = slice.Macroblock;
        for (var row = area.Y >> 2; row < (area.Y + area.Height) >> 2; row++)
        {
            for (var column = area.X >> 2; column < (area.X + area.Width) >> 2; column++)
            {
                macroblock.MotionDone[list] |= 1 << ((row * H264FullTables.BlocksAcross) + column);
            }
        }
    }

    /// <summary>Stores the reference of an 8x8 quarter of the current macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="quarter">The quarter, 0 to 3.</param>
    /// <param name="reference">The reference index, or -1 when the list is not used.</param>
    internal static void StoreReference(H264FullSlice slice, int list, int quarter, int reference)
    {
        var picture = slice.Picture;
        var index = (slice.Macroblock.Address * H264FullPicture.QuartersPerMacroblock) + quarter;
        picture.ReferenceIndices[list][index] = (sbyte)reference;
        picture.ReferencePictures[list][index] = reference < 0 ? -1 : slice.ReferenceOf(list, reference).Identifier;
    }

    /// <summary>Takes the component-wise median of three neighbours, with the special cases of 8.4.1.3.1.</summary>
    /// <param name="left">Neighbour A.</param>
    /// <param name="above">Neighbour B.</param>
    /// <param name="corner">Neighbour C, or D when C is not available.</param>
    /// <param name="reference">The reference index of the partition.</param>
    /// <returns>The prediction.</returns>
    private static H264FullVector Median(H264FullNeighbourMotion left, H264FullNeighbourMotion above, H264FullNeighbourMotion corner, int reference)
    {
        if (!above.Available && !corner.Available && left.Available)
        {
            above = left;
            corner = left;
        }

        var matches = (left.Reference == reference ? 1 : 0) + (above.Reference == reference ? 1 : 0) + (corner.Reference == reference ? 1 : 0);
        if (matches == 1)
        {
            var only = OnlyMatch(left, above, corner, reference);
            return new(only.X, only.Y);
        }

        return new(MedianOf(left.X, above.X, corner.X), MedianOf(left.Y, above.Y, corner.Y));
    }

    /// <summary>Picks the one neighbour whose reference index matches.</summary>
    /// <param name="left">Neighbour A.</param>
    /// <param name="above">Neighbour B.</param>
    /// <param name="corner">Neighbour C, or D when C is not available.</param>
    /// <param name="reference">The reference index of the partition.</param>
    /// <returns>The first neighbour that matches, or the corner neighbour when neither of the first two does.</returns>
    private static H264FullNeighbourMotion OnlyMatch(H264FullNeighbourMotion left, H264FullNeighbourMotion above, H264FullNeighbourMotion corner, int reference)
    {
        if (left.Reference == reference)
        {
            return left;
        }

        return above.Reference == reference ? above : corner;
    }

    /// <summary>Gets the median of three numbers.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second number.</param>
    /// <param name="third">The third number.</param>
    /// <returns>The median.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int MedianOf(int first, int second, int third) => Math.Max(Math.Min(first, second), Math.Min(Math.Max(first, second), third));

    /// <summary>Checks whether a neighbour has reference 0 and no motion.</summary>
    /// <param name="neighbour">The neighbour.</param>
    /// <returns>Whether the neighbour is still.</returns>
    private static bool IsStill(H264FullNeighbourMotion neighbour) => neighbour.Reference == 0 && neighbour.X == 0 && neighbour.Y == 0;
}
