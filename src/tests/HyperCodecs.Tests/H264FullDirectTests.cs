// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how temporal direct prediction of the full engine maps the picture a co-located block referred to onto list 0.</summary>
public sealed class H264FullDirectTests
{
    /// <summary>The identity of the frame the co-located blocks refer to.</summary>
    private const int TargetIdentifier = 7;

    /// <summary>The identity of another frame in list 0.</summary>
    private const int OtherIdentifier = 8;

    /// <summary>The bits that hold the structure in the identity of a picture a block refers to.</summary>
    private const int StructureBits = 2;

    /// <summary>The picture order count of the target frame.</summary>
    private const int TargetOrder = 4;

    /// <summary>The arrangements to try.</summary>
    private static readonly Case[] Cases =
    [
        new(new(H264FullStructure.Frame, true, true, true, false, false, false, 3, 0, 1, H264FullColocated.OneToOne), H264FullStructure.Bottom, 2),
        new(new(H264FullStructure.Frame, true, true, true, false, false, false, 3, 0, 1, H264FullColocated.OneToOne), H264FullStructure.Top, 3),
        new(new(H264FullStructure.Frame, true, true, false, false, false, false, 3, 0, 1, H264FullColocated.OneToOne), H264FullStructure.Top, 2),
        new(new(H264FullStructure.Frame, true, false, false, false, false, false, 3, 0, 1, H264FullColocated.FieldToFrame), H264FullStructure.Frame, 1),
        new(new(H264FullStructure.Top, false, false, false, true, false, false, 1, 0, 1, H264FullColocated.FrameToField), H264FullStructure.Frame, 1),
        new(new(H264FullStructure.Frame, true, true, false, true, true, false, 3, 0, 2, H264FullColocated.FrameToField), H264FullStructure.Frame, 2),
        new(new(H264FullStructure.Frame, false, false, false, true, false, false, 3, 0, 3, H264FullColocated.OneToOne), H264FullStructure.Frame, 1),
        new(new(H264FullStructure.Top, false, false, false, false, false, false, 1, 0, 1, H264FullColocated.OneToOne), H264FullStructure.Top, 1),
    ];

    /// <summary>Gets the index of each arrangement.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> CaseIndexes() => Enumerable.Range(0, Cases.Length);

    /// <summary>Checks the index in list 0 that each arrangement maps the referenced picture to.</summary>
    /// <param name="index">The index of the arrangement.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(CaseIndexes))]
    public async Task Derive_Temporal_MapsTheReferencedPictureToList0(int index)
    {
        var test = Cases[index];
        var (slice, target) = Prepare(test);
        H264FullDirect.Derive(slice, 1);
        await Assert.That((int)slice.Picture.ReferenceIndices[0][slice.Macroblock.Address * H264FullPicture.QuartersPerMacroblock]).IsEqualTo(test.ExpectedIndex);
        await Assert.That(target.UniqueIdentifier).IsEqualTo(TargetIdentifier);
    }

    /// <summary>Checks that a co-located block that refers to a picture the slice does not hold is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_Temporal_WithAnEmptyList0_IsRefused()
    {
        var (slice, _) = Prepare(Cases[0]);
        slice.ListSizes[0] = 0;
        await Assert.That(() => H264FullDirect.Derive(slice, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a missing picture in list 0 is skipped when looking for the referenced picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Derive_Temporal_SkipsAMissingPictureInList0()
    {
        var (slice, target) = Prepare(Cases[0]);
        H264FullSliceFixture.SetList(slice, 0, H264FullStructure.Frame, null, target);
        H264FullDirect.Derive(slice, 1);
        await Assert.That((int)slice.Picture.ReferenceIndices[0][slice.Macroblock.Address * H264FullPicture.QuartersPerMacroblock]).IsEqualTo(Cases[0].ExpectedIndex);
    }

    /// <summary>Makes the slice for an arrangement, with list 0 holding another frame and then the target frame.</summary>
    /// <param name="test">The arrangement.</param>
    /// <returns>The slice and the target frame.</returns>
    private static (H264FullSlice Slice, H264FullFrame Target) Prepare(Case test)
    {
        var (slice, reference) = H264FullColocatedTests.Build(test.Layout);
        H264FullSliceFixture.FillMotion(reference, (TargetIdentifier << StructureBits) | (int)test.TargetStructure);
        var target = H264FullSliceFixture.NewFrame(TargetIdentifier, true, false);
        target.TopOrder = TargetOrder;
        target.BottomOrder = TargetOrder;
        var other = H264FullSliceFixture.NewFrame(OtherIdentifier, true, false);
        H264FullSliceFixture.SetList(slice, 0, test.Layout.Structure, other, target);
        return (slice, target);
    }

    /// <summary>An arrangement and the index in list 0 that it must give.</summary>
    /// <param name="Layout">The arrangement of the current picture and the reference.</param>
    /// <param name="TargetStructure">The part of the target frame the co-located blocks refer to.</param>
    /// <param name="ExpectedIndex">The index in list 0 that the direct block gets.</param>
    private sealed record Case(H264FullColocatedTests.Layout Layout, H264FullStructure TargetStructure, int ExpectedIndex);
}
