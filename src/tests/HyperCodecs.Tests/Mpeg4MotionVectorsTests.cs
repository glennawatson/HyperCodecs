// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests how MPEG-4 motion vectors are predicted at the start of a video packet.</summary>
public sealed class Mpeg4MotionVectorsTests
{
    /// <summary>The macroblocks across the test picture.</summary>
    private const int Columns = 3;

    /// <summary>The macroblock rows of the test picture.</summary>
    private const int Rows = 2;

    /// <summary>The horizontal component of the left neighbour.</summary>
    private const int Left = 6;

    /// <summary>The horizontal component of the above right neighbour.</summary>
    private const int Corner = 2;

    /// <summary>The column of the later macroblock.</summary>
    private const int LaterColumn = 1;

    /// <summary>The column where the next packet starts.</summary>
    private const int PacketColumn = 2;

    /// <summary>The block column of the first block of the later macroblock.</summary>
    private const int LaterBlockColumn = 2;

    /// <summary>The distance in blocks from the first block of a macroblock to its above right neighbour.</summary>
    private const int FarOffset = 2;

    /// <summary>The second luminance block, which sits to the right of the first.</summary>
    private const int SecondBlock = 1;

    /// <summary>Checks that the second block of the first macroblock takes the median of its left and above right vectors when the next packet starts to its right.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_SecondBlockBeforeThePacketStart_UsesTheMedianWithZero()
    {
        var picture = new Mpeg4Picture(Columns, Rows);
        picture.VectorX[picture.BlockIndex(0, 0)] = Left;
        picture.VectorY[picture.BlockIndex(0, 0)] = -Left;
        picture.VectorX[picture.BlockIndex(Columns - 1, -1)] = Corner;
        picture.VectorY[picture.BlockIndex(Columns - 1, -1)] = -Corner;
        var vector = Mpeg4MotionVectors.Predict(picture, 0, 0, SecondBlock, new(1, 0, true));
        Mpeg4Vector expected = new(Corner, -Corner);
        await Assert.That(vector).IsEqualTo(expected);
    }

    /// <summary>Checks that the first block of the first macroblock takes the above right vector as it is when the next packet starts to its right.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_FirstBlockOfTheFirstColumnBeforeThePacketStart_UsesTheAboveRightVector()
    {
        var picture = new Mpeg4Picture(Columns, Rows);
        picture.VectorX[picture.BlockIndex(0, 0)] = Left;
        picture.VectorY[picture.BlockIndex(0, 0)] = -Left;
        picture.VectorX[picture.BlockIndex(FarOffset, -1)] = Corner;
        picture.VectorY[picture.BlockIndex(FarOffset, -1)] = -Corner;
        var vector = Mpeg4MotionVectors.Predict(picture, 0, 0, 0, new(1, 0, true));
        Mpeg4Vector expected = new(Corner, -Corner);
        await Assert.That(vector).IsEqualTo(expected);
    }

    /// <summary>Checks that the first block of a later macroblock takes the median of its left and above right vectors when the next packet starts to its right.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_FirstBlockOfALaterColumnBeforeThePacketStart_UsesTheMedianWithZero()
    {
        var picture = new Mpeg4Picture(Columns, Rows);
        picture.VectorX[picture.BlockIndex(LaterBlockColumn - 1, 0)] = Left;
        picture.VectorY[picture.BlockIndex(LaterBlockColumn - 1, 0)] = -Left;
        picture.VectorX[picture.BlockIndex(LaterBlockColumn + FarOffset, -1)] = Corner;
        picture.VectorY[picture.BlockIndex(LaterBlockColumn + FarOffset, -1)] = -Corner;
        var vector = Mpeg4MotionVectors.Predict(picture, LaterColumn, 0, 0, new(PacketColumn, 0, true));
        Mpeg4Vector expected = new(Corner, -Corner);
        await Assert.That(vector).IsEqualTo(expected);
    }
}
