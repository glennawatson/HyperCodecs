// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks the rules that decide whether the motion of two blocks makes their edge get deblocked (8.7.2.4).</summary>
public sealed class H265BoundaryStrengthTests
{
    /// <summary>The distance in quarter samples that counts as far apart.</summary>
    private const int Far = 4;

    /// <summary>A picture order count of the first reference.</summary>
    private const int First = 8;

    /// <summary>A picture order count of the second reference.</summary>
    private const int Second = 16;

    /// <summary>Checks the motion of blocks that predict from one list each.</summary>
    /// <param name="sameReference">Whether both blocks use the same picture.</param>
    /// <param name="distance">How far apart the vectors are.</param>
    /// <param name="secondList">Whether the blocks use list 1 instead of list 0.</param>
    /// <param name="expected">Whether the edge is filtered.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, 0, false, false)]
    [Arguments(true, Far, false, true)]
    [Arguments(false, 0, false, true)]
    [Arguments(true, 0, true, false)]
    [Arguments(true, Far, true, true)]
    public async Task MotionDiffers_SingleList_ComparesPictureAndVector(bool sameReference, int distance, bool secondList, bool expected)
    {
        var references = References();
        var other = References();
        other.PictureOrderCount0[0] = sameReference ? First : Second;
        other.PictureOrderCount1[0] = sameReference ? Second : First;
        var preceding = secondList ? new H265PredictionUnitMotion(default, default, -1, 0) : new(default, default, 0, -1);
        var vector = new MotionVector(distance, 0);
        var following = secondList ? new H265PredictionUnitMotion(default, vector, -1, 0) : new(vector, default, 0, -1);
        await Assert.That(H265BoundaryStrength.MotionDiffers(preceding, references, following, other)).IsEqualTo(expected);
    }

    /// <summary>Checks that a block that predicts from one list and a block that predicts from two always differ.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MotionDiffers_DifferentListCounts_Differ()
    {
        var references = References();
        var single = new H265PredictionUnitMotion(default, default, 0, -1);
        var both = new H265PredictionUnitMotion(default, default, 0, 0);
        await Assert.That(H265BoundaryStrength.MotionDiffers(single, references, both, references)).IsTrue();
    }

    /// <summary>Checks the motion of two bi-predicted blocks whose references are the same pictures in the same order.</summary>
    /// <param name="before0">The x of the list 0 vector of the first block.</param>
    /// <param name="before1">The x of the list 1 vector of the first block.</param>
    /// <param name="after0">The x of the list 0 vector of the second block.</param>
    /// <param name="after1">The x of the list 1 vector of the second block.</param>
    /// <param name="samePicture">Whether both lists of each block hold the same picture.</param>
    /// <param name="expected">Whether the edge is filtered.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, 0, 0, false, false)]
    [Arguments(0, Far, Far, 0, false, true)]
    [Arguments(0, Far, 0, Far, false, false)]
    [Arguments(0, Far, Far, 0, true, false)]
    [Arguments(0, 0, Far, Far, true, true)]
    public async Task MotionDiffers_BidirectionalWithTheSameReferences_ComparesTheMatchingVectors(int before0, int before1, int after0, int after1, bool samePicture, bool expected)
    {
        var references = References();
        if (samePicture)
        {
            references.PictureOrderCount1[0] = First;
        }

        var preceding = new H265PredictionUnitMotion(new(before0, 0), new(before1, 0), 0, 0);
        var following = new H265PredictionUnitMotion(new(after0, 0), new(after1, 0), 0, 0);
        await Assert.That(H265BoundaryStrength.MotionDiffers(preceding, references, following, references)).IsEqualTo(expected);
    }

    /// <summary>Checks the motion of two bi-predicted blocks whose references are the same pictures in the opposite order, and blocks whose pictures differ.</summary>
    /// <param name="distance">How far apart the vectors of opposite lists are.</param>
    /// <param name="swapped">Whether the second block lists the pictures in the opposite order, rather than naming other pictures.</param>
    /// <param name="expected">Whether the edge is filtered.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, true, false)]
    [Arguments(Far, true, true)]
    [Arguments(0, false, true)]
    public async Task MotionDiffers_BidirectionalWithOtherReferences_ComparesByPicture(int distance, bool swapped, bool expected)
    {
        var references = References();
        var other = References();
        other.PictureOrderCount0[0] = swapped ? Second : Second + First;
        other.PictureOrderCount1[0] = swapped ? First : Second + First;
        var preceding = new H265PredictionUnitMotion(default, default, 0, 0);
        var following = new H265PredictionUnitMotion(new(distance, 0), default, 0, 0);
        await Assert.That(H265BoundaryStrength.MotionDiffers(preceding, references, following, other)).IsEqualTo(expected);
    }

    /// <summary>Makes reference lists whose first entries are two different pictures.</summary>
    /// <returns>The lists.</returns>
    private static H265SliceReferences References()
    {
        var references = new H265SliceReferences();
        references.PictureOrderCount0[0] = First;
        references.PictureOrderCount1[0] = Second;
        return references;
    }
}
