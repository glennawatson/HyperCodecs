// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads motion vector components and predicts the vector of a block from its neighbours (ISO/IEC 14496-2 sections 6.3.6 and 7.6.3).</summary>
internal static class Mpeg4MotionVectors
{
    /// <summary>The number of bits a motion vector component has before its range code is added.</summary>
    private const int BaseRangeBits = 5;

    /// <summary>The number of bits in an <see cref="int"/>.</summary>
    private const int IntegerBits = 32;

    /// <summary>The distance from the first block to its above right neighbour, which is in the next macroblock.</summary>
    private const int AboveRightFar = 2;

    /// <summary>Gets the distance from a block to its above right neighbour for each block of a macroblock, before the row offset.</summary>
    private static ReadOnlySpan<sbyte> AboveRightOffsets => [AboveRightFar, 1, 1, -1];

    /// <summary>Reads one motion vector component.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="predictor">The predicted component.</param>
    /// <param name="rangeCode">The motion vector range code, from 1 to 7.</param>
    /// <returns>The component, wrapped into the range the code allows.</returns>
    /// <exception cref="InvalidDataException">The difference code is invalid.</exception>
    internal static int ReadComponent(scoped ref MostSignificantBitReader bits, int predictor, int rangeCode)
    {
        var symbol = Mpeg4Codes.MotionDifferences.Decode(ref bits);
        if (symbol < 0)
        {
            throw new InvalidDataException("An MPEG-4 motion vector has an invalid difference code.");
        }

        var code = symbol + Mpeg4Codes.FirstMotionDifference;
        if (code == 0)
        {
            return predictor;
        }

        var shift = rangeCode - 1;
        var difference = Math.Abs(code);
        if (shift != 0)
        {
            difference = ((((difference - 1) << shift) | (int)bits.Read(shift)) + 1);
        }

        var value = predictor + (code < 0 ? -difference : difference);
        var unused = IntegerBits - BaseRangeBits - rangeCode;
        return (value << unused) >> unused;
    }

    /// <summary>Predicts the vector of a block as the median of its left, above and above right neighbours.</summary>
    /// <param name="picture">The picture holding the vectors decoded so far.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="block">The luminance block number in the macroblock.</param>
    /// <param name="packet">Where the current video packet starts and whether the macroblock is on its first row.</param>
    /// <returns>The predicted vector.</returns>
    internal static Mpeg4Vector Predict(Mpeg4Picture picture, int column, int row, int block, in Mpeg4PacketPosition packet)
    {
        var index = picture.BlockIndex((column * Mpeg4Constants.LuminanceBlocksAcross) + (block & 1), (row * Mpeg4Constants.LuminanceBlocksAcross) + (block >> 1));
        var left = index - 1;
        var above = index - picture.BlockStride;
        var aboveRight = index + AboveRightOffsets[block] - picture.BlockStride;
        return packet.IsFirstRow && block < Mpeg4Constants.FourthLuminanceBlock
            ? PredictOnFirstRow(picture, column, block, left, above, aboveRight, packet)
            : Median(picture, left, above, aboveRight);
    }

    /// <summary>Predicts a vector on the first macroblock row of a video packet, where the row above belongs to another packet.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="block">The block number, from 0 to 2.</param>
    /// <param name="left">The index of the left neighbour.</param>
    /// <param name="above">The index of the above neighbour.</param>
    /// <param name="aboveRight">The index of the above right neighbour.</param>
    /// <param name="packet">The packet position.</param>
    /// <returns>The predicted vector.</returns>
    private static Mpeg4Vector PredictOnFirstRow(Mpeg4Picture picture, int column, int block, int left, int above, int aboveRight, in Mpeg4PacketPosition packet)
    {
        var leftVector = new Mpeg4Vector(picture.VectorX[left], picture.VectorY[left]);
        if (block == Mpeg4Constants.ThirdLuminanceBlock)
        {
            if (column == packet.Column)
            {
                picture.VectorX[left] = 0;
                picture.VectorY[left] = 0;
            }

            return Median(picture, left, above, aboveRight);
        }

        var nextPacketStartsRight = column + 1 == packet.Column;
        if (block == 0 && column == packet.Column)
        {
            return default;
        }

        if (!nextPacketStartsRight)
        {
            return leftVector;
        }

        var corner = new Mpeg4Vector(picture.VectorX[aboveRight], picture.VectorY[aboveRight]);
        return block == 0 && column == 0 ? corner : new(MedianOfThree(leftVector.X, 0, corner.X), MedianOfThree(leftVector.Y, 0, corner.Y));
    }

    /// <summary>Takes the median of three neighbouring vectors.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="left">The index of the left neighbour.</param>
    /// <param name="above">The index of the above neighbour.</param>
    /// <param name="aboveRight">The index of the above right neighbour.</param>
    /// <returns>The median vector.</returns>
    private static Mpeg4Vector Median(Mpeg4Picture picture, int left, int above, int aboveRight) =>
        new(
            MedianOfThree(picture.VectorX[left], picture.VectorX[above], picture.VectorX[aboveRight]),
            MedianOfThree(picture.VectorY[left], picture.VectorY[above], picture.VectorY[aboveRight]));

    /// <summary>Takes the median of three numbers.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second number.</param>
    /// <param name="third">The third number.</param>
    /// <returns>The median.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int MedianOfThree(int first, int second, int third) =>
        Math.Max(Math.Min(first, second), Math.Min(Math.Max(first, second), third));
}
