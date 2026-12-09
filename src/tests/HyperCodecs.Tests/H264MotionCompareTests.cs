// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the comparison of the motion of two blocks that decides the strength of a deblocking edge.</summary>
public sealed class H264MotionCompareTests
{
    /// <summary>The identifier of the first picture.</summary>
    private const int First = 5;

    /// <summary>The identifier of the second picture.</summary>
    private const int Second = 6;

    /// <summary>The identifier of an unused list.</summary>
    private const int Unused = -1;

    /// <summary>The distance at which two vectors count as far apart.</summary>
    private const int FarApart = 8;

    /// <summary>The column of a block in the second reference group of a row.</summary>
    private const int SecondGroupColumn = 2;

    /// <summary>The number of reference groups in a macroblock.</summary>
    private const int Groups = 4;

    /// <summary>A vector with no motion.</summary>
    private static readonly MotionVector Still = new(0, 0);

    /// <summary>A vector far from no motion.</summary>
    private static readonly MotionVector Far = new(FarApart, 0);

    /// <summary>Checks that blocks that use a different number of lists differ.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Differs_WithADifferentNumberOfLists_IsTrue() =>
        await Assert.That(H264MotionCompare.Differs(new(First, Still, Unused, Still), new(First, Still, Second, Still))).IsTrue();

    /// <summary>Checks the comparison of blocks that use one list each.</summary>
    /// <param name="firstPicture">The picture of the first block.</param>
    /// <param name="secondPicture">The picture of the second block.</param>
    /// <param name="secondFar">Whether the vector of the second block is far from the first.</param>
    /// <param name="expected">Whether the blocks differ.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(First, First, false, false)]
    [Arguments(First, First, true, true)]
    [Arguments(First, Second, false, true)]
    public async Task Differs_WithOneListEach_ComparesPictureAndVector(int firstPicture, int secondPicture, bool secondFar, bool expected) =>
        await Assert.That(H264MotionCompare.Differs(new(firstPicture, Still, Unused, Still), new(secondPicture, secondFar ? Far : Still, Unused, Still))).IsEqualTo(expected);

    /// <summary>Checks the comparison of blocks that use both lists.</summary>
    /// <param name="secondPicture0">The list 0 picture of the second block; the first block uses the first picture then the second.</param>
    /// <param name="secondPicture1">The list 1 picture of the second block.</param>
    /// <param name="secondVector0Far">Whether the list 0 vector of the second block is far; the first block has no motion then a far vector.</param>
    /// <param name="secondVector1Far">Whether the list 1 vector of the second block is far.</param>
    /// <param name="expected">Whether the blocks differ.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(First, First, false, true, true)]
    [Arguments(First, Second, false, true, false)]
    [Arguments(First, Second, true, false, true)]
    [Arguments(Second, First, true, false, false)]
    [Arguments(Second, First, false, true, true)]
    public async Task Differs_WithTwoListsEach_ComparesPicturesAndVectors(int secondPicture0, int secondPicture1, bool secondVector0Far, bool secondVector1Far, bool expected)
    {
        var first = new H264BlockMotion(First, Still, Second, Far);
        var second = new H264BlockMotion(secondPicture0, secondVector0Far ? Far : Still, secondPicture1, secondVector1Far ? Far : Still);
        await Assert.That(H264MotionCompare.Differs(first, second)).IsEqualTo(expected);
    }

    /// <summary>Checks that blocks that use the same picture twice differ only when both ways of pairing the vectors are far apart.</summary>
    /// <param name="secondVector0">The list 0 vector of the second block.</param>
    /// <param name="secondVector1">The list 1 vector of the second block.</param>
    /// <param name="expected">Whether the blocks differ.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, true)]
    [Arguments(0, FarApart, false)]
    [Arguments(FarApart, FarApart, true)]
    [Arguments(FarApart, 0, false)]
    public async Task Differs_WithTheSamePictureTwice_NeedsBothPairingsToBeFar(int secondVector0, int secondVector1, bool expected)
    {
        var first = new H264BlockMotion(First, Still, First, Far);
        var second = new H264BlockMotion(First, new(secondVector0, 0), First, new(secondVector1, 0));
        await Assert.That(H264MotionCompare.Differs(first, second)).IsEqualTo(expected);
    }

    /// <summary>Checks the comparison of two blocks of a picture and the test for one reference index in a macroblock.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Differs_OfBlocksOfAPicture_ReadsTheirMotion()
    {
        var picture = new H264Picture(1, 1);
        picture.Field0.ReferenceUniqueIdentifier[0] = First;
        picture.Field0.ReferenceUniqueIdentifier[1] = Second;
        picture.Field1.ReferenceUniqueIdentifier[0] = Unused;
        picture.Field1.ReferenceUniqueIdentifier[1] = Unused;
        await Assert.That(H264MotionCompare.Differs(picture, new(0, 0, 0), new(0, 1, 0))).IsFalse();
        await Assert.That(H264MotionCompare.Differs(picture, new(0, 0, 0), new(0, SecondGroupColumn, 0))).IsTrue();
        await Assert.That(H264MotionCompare.HasUniformIndices(picture, 0)).IsTrue();
        picture.Field0.ReferenceIndex[Groups - 1] = 1;
        await Assert.That(H264MotionCompare.HasUniformIndices(picture, 0)).IsFalse();
        picture.Field0.ReferenceIndex[Groups - 1] = 0;
        picture.Field1.ReferenceIndex[Groups - 1] = 1;
        await Assert.That(H264MotionCompare.HasUniformIndices(picture, 0)).IsFalse();
    }
}
