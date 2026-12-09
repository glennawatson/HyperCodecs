// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the comparison of blocks that both use two lists, in the full engine's deblocking strength.</summary>
public sealed class H264FullStrengthTests
{
    /// <summary>The identifier of the first picture.</summary>
    private const int First = 5;

    /// <summary>The identifier of the second picture.</summary>
    private const int Second = 6;

    /// <summary>The distance at which two vectors count as far apart.</summary>
    private const int FarApart = 8;

    /// <summary>The vertical limit.</summary>
    private const int VerticalLimit = 4;

    /// <summary>The index of the vectors of the block after the edge.</summary>
    private const int AfterIndex = 2;

    /// <summary>Checks that two blocks hold the same pictures only when both pictures match, straight or crossed.</summary>
    /// <param name="afterFirst">The list 0 picture of the block after the edge.</param>
    /// <param name="afterSecond">The list 1 picture of the block after the edge.</param>
    /// <param name="expected">Whether the pictures are the same.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(First, Second, true)]
    [Arguments(First, First, false)]
    [Arguments(Second, First, true)]
    [Arguments(Second, Second, false)]
    public async Task HoldSamePictures_NeedsBothPicturesToMatch(int afterFirst, int afterSecond, bool expected) =>
        await Assert.That(H264FullStrength.HoldSamePictures(new(First, Second, 0), new(afterFirst, afterSecond, 0))).IsEqualTo(expected);

    /// <summary>Checks the comparison of two blocks whose lists hold different or identical pictures.</summary>
    /// <param name="beforePicture1">The list 1 picture of the block before the edge; its list 0 picture is the first picture.</param>
    /// <param name="afterPicture0">The list 0 picture of the block after the edge.</param>
    /// <param name="afterVector0">The list 0 horizontal vector of the block after the edge; the block before has no motion in list 0.</param>
    /// <param name="afterVector1">The list 1 horizontal vector of the block after the edge; the block before has a far vector in list 1.</param>
    /// <param name="expected">Whether the motion differs.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Second, First, 0, FarApart, false)]
    [Arguments(Second, First, FarApart, FarApart, true)]
    [Arguments(Second, Second, FarApart, 0, false)]
    [Arguments(Second, Second, 0, FarApart, true)]
    [Arguments(First, First, 0, FarApart, false)]
    [Arguments(First, First, FarApart, FarApart, true)]
    [Arguments(First, First, 0, 0, true)]
    public async Task TwoListsDiffer_ComparesStraightOrCrossed(int beforePicture1, int afterPicture0, int afterVector0, int afterVector1, bool expected)
    {
        var picture = new H264FullPicture();
        picture.Begin(1, 1, H264FullStructure.Frame, false);
        picture.Vectors[0][0] = 0;
        picture.Vectors[1][0] = FarApart;
        picture.Vectors[0][AfterIndex] = (short)afterVector0;
        picture.Vectors[1][AfterIndex] = (short)afterVector1;
        var before = new H264FullBlockMotion(First, beforePicture1, 0);
        var after = new H264FullBlockMotion(afterPicture0, afterPicture0 == First ? beforePicture1 : First, AfterIndex);
        await Assert.That(H264FullStrength.TwoListsDiffer(picture, before, after, VerticalLimit)).IsEqualTo(expected);
    }
}
