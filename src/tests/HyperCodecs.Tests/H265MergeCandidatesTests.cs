// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks the temporal and combined merge candidates and the choice of the list of co-located motion.</summary>
public sealed class H265MergeCandidatesTests
{
    /// <summary>A picture order count.</summary>
    private const int First = 4;

    /// <summary>Another picture order count.</summary>
    private const int Second = 8;

    /// <summary>The x of the test vector.</summary>
    private const int VectorX = 5;

    /// <summary>The y of the test vector.</summary>
    private const int VectorY = -3;

    /// <summary>Checks that a temporal candidate uses the lists that gave a vector and refers to the first picture of each.</summary>
    /// <param name="useL0">Whether list 0 gave a vector.</param>
    /// <param name="useL1">Whether list 1 gave a vector.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task TemporalCandidate_UsesTheListsThatGaveVectors(bool useL0, bool useL1)
    {
        var vector0 = new MotionVector(VectorX, VectorY);
        var vector1 = new MotionVector(VectorY, VectorX);
        var candidate = H265MergeCandidates.TemporalCandidate(useL0, vector0, useL1, vector1);
        await Assert.That(candidate.UsesList0).IsEqualTo(useL0);
        await Assert.That(candidate.UsesList1).IsEqualTo(useL1);
        await Assert.That(candidate.Vector0).IsEqualTo(useL0 ? vector0 : default);
        await Assert.That(candidate.Vector1).IsEqualTo(useL1 ? vector1 : default);
    }

    /// <summary>Checks which pairs of candidates combine.</summary>
    /// <param name="firstUsesL0">Whether the first candidate predicts from list 0.</param>
    /// <param name="secondUsesL1">Whether the second candidate predicts from list 1.</param>
    /// <param name="samePicture">Whether the two pictures are the same.</param>
    /// <param name="sameVector">Whether the two vectors are the same.</param>
    /// <param name="expected">Whether they combine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, false, false, false)]
    [Arguments(true, false, false, false, false)]
    [Arguments(true, true, true, true, false)]
    [Arguments(true, true, false, true, true)]
    [Arguments(true, true, true, false, true)]
    public async Task CanCombine_NeedsDifferentPicturesOrVectors(bool firstUsesL0, bool secondUsesL1, bool samePicture, bool sameVector, bool expected)
    {
        var set = H265SequenceParameterSetReader.Read(new H265TestSequenceParameterSet().Build());
        List<H265Picture> list0 = [new(set) { PictureOrderCount = First }];
        List<H265Picture> list1 = [new(set) { PictureOrderCount = samePicture ? First : Second }];
        var vector = new MotionVector(VectorX, VectorY);
        var first = new H265PredictionUnitMotion(vector, default, (sbyte)(firstUsesL0 ? 0 : -1), -1);
        var second = new H265PredictionUnitMotion(default, sameVector ? vector : default, -1, (sbyte)(secondUsesL1 ? 0 : -1));
        await Assert.That(H265MergeCandidates.CanCombine(first, second, list0, list1)).IsEqualTo(expected);
    }

    /// <summary>Checks which list of a co-located block supplies the vector.</summary>
    /// <param name="usesL0">Whether the co-located block predicts from list 0.</param>
    /// <param name="usesL1">Whether the co-located block predicts from list 1.</param>
    /// <param name="noBackward">Whether no reference comes after the current picture.</param>
    /// <param name="fromL0">Whether the slice takes the co-located picture from list 0.</param>
    /// <param name="expected">The list that supplies the vector.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, false, false, 1)]
    [Arguments(true, false, false, false, 0)]
    [Arguments(true, true, true, false, 1)]
    [Arguments(true, true, false, true, 1)]
    [Arguments(true, true, false, false, 0)]
    public async Task ColocatedList_FollowsTheListsTheBlockUses(bool usesL0, bool usesL1, bool noBackward, bool fromL0, int expected)
    {
        var context = new H265SliceContext(new H265PredictionBuffers()) { Header = new(), NoBackwardPrediction = noBackward };
        context.Header.References.CollocatedFromL0 = fromL0;
        var motion = new H265PredictionUnitMotion(default, default, (sbyte)(usesL0 ? 0 : -1), (sbyte)(usesL1 ? 0 : -1));
        await Assert.That(H265TemporalMotion.ColocatedList(context, motion, 1)).IsEqualTo(noBackward && usesL0 && usesL1 ? 1 : expected);
    }
}
