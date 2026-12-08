// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks where the full engine finds the co-located partition of a direct predicted block, for every mix of frames, fields and macroblock pairs.</summary>
public sealed class H264FullColocatedTests
{
    /// <summary>The identity of the frame being decoded.</summary>
    private const int CurrentIdentifier = 1;

    /// <summary>The identity of the reference frame.</summary>
    private const int ReferenceIdentifier = 2;

    /// <summary>The identity of the picture the co-located blocks refer to.</summary>
    private const int TargetPicture = 28;

    /// <summary>The row of luma in the lower half of a macroblock.</summary>
    private const int LowerHalf = 8;

    /// <summary>The kinds of arrangement of the current picture and its reference.</summary>
    private static readonly Layout[] Layouts =
    [
        new(H264FullStructure.Frame, false, false, false, true, false, false, 3, 0, 3, H264FullColocated.OneToOne),
        new(H264FullStructure.Frame, false, false, false, false, false, false, 3, 0, 1, H264FullColocated.FieldToFrame),
        new(H264FullStructure.Frame, false, false, false, false, false, true, 3, 0, 1, H264FullColocated.FieldToFrame),
        new(H264FullStructure.Top, false, false, false, true, false, false, 1, 0, 1, H264FullColocated.FrameToField),
        new(H264FullStructure.Top, false, false, false, true, false, false, 1, LowerHalf, 3, H264FullColocated.FrameToField),
        new(H264FullStructure.Top, false, false, false, false, false, false, 1, 0, 1, H264FullColocated.OneToOne),
        new(H264FullStructure.Top, false, false, false, true, true, false, 1, 0, 2, H264FullColocated.FrameToField),
        new(H264FullStructure.Top, false, false, false, true, true, false, 1, LowerHalf, 3, H264FullColocated.FrameToField),
        new(H264FullStructure.Top, false, false, false, true, true, true, 1, 0, 2, H264FullColocated.OneToOne),
        new(H264FullStructure.Bottom, false, false, false, true, true, true, 1, 0, 3, H264FullColocated.OneToOne),
        new(H264FullStructure.Frame, true, false, false, false, false, false, 3, 0, 1, H264FullColocated.FieldToFrame),
        new(H264FullStructure.Frame, true, true, true, false, false, false, 3, 0, 1, H264FullColocated.OneToOne),
        new(H264FullStructure.Frame, true, true, false, false, false, false, 3, 0, 1, H264FullColocated.OneToOne),
        new(H264FullStructure.Frame, true, false, false, true, true, true, 2, 0, 3, H264FullColocated.FieldToFrame),
        new(H264FullStructure.Frame, true, false, false, true, true, true, 2, 0, 2, H264FullColocated.FieldToFrame, true),
        new(H264FullStructure.Frame, true, true, false, true, true, false, 3, LowerHalf, 3, H264FullColocated.FrameToField),
        new(H264FullStructure.Frame, true, true, false, true, true, false, 3, 0, 2, H264FullColocated.FrameToField),
        new(H264FullStructure.Frame, true, false, false, true, true, false, 3, 0, 3, H264FullColocated.OneToOne),
        new(H264FullStructure.Frame, true, true, false, true, true, true, 3, 0, 3, H264FullColocated.OneToOne),
        new(H264FullStructure.Frame, false, false, false, false, false, false, 3, 0, 1, H264FullColocated.FieldToFrame, true),
    ];

    /// <summary>Gets the index of each arrangement.</summary>
    /// <returns>The indexes.</returns>
    public static IEnumerable<int> LayoutIndexes() => Enumerable.Range(0, Layouts.Length);

    /// <summary>Checks that every arrangement finds the macroblock and the scale the standard gives it.</summary>
    /// <param name="index">The index of the arrangement.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(LayoutIndexes))]
    public async Task Find_FindsTheMacroblockAndScaleOfEachArrangement(int index)
    {
        var layout = Layouts[index];
        var (slice, reference) = Build(layout);
        var found = H264FullColocated.Find(slice, 0, layout.LumaY);
        await Assert.That(found.Reference).IsEqualTo(0);
        await Assert.That(found.X).IsEqualTo(layout.ExpectedAddress);
        await Assert.That(found.Scale).IsEqualTo(layout.ExpectedScale);
        await Assert.That(found.ReferencePicture).IsEqualTo(TargetPicture);
        await Assert.That(reference.UniqueIdentifier).IsEqualTo(ReferenceIdentifier);
    }

    /// <summary>Checks that a missing first picture of list 1 gives a co-located partition without motion.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_WithAMissingPicture_IsStill()
    {
        var (slice, _) = Build(Layouts[0]);
        H264FullSliceFixture.SetList(slice, 1, H264FullStructure.Frame, [null]);
        await Assert.That(H264FullColocated.Find(slice, 0, 0)).IsEqualTo(H264FullColocated.Still);
    }

    /// <summary>Checks that a reference picture of another width, one with fewer macroblocks than the address, and an intra macroblock all give a partition without motion.</summary>
    /// <param name="width">The width of the reference in macroblocks.</param>
    /// <param name="rows">The height of the reference frame in macroblocks.</param>
    /// <param name="inter">Whether the macroblocks of the reference are inter coded.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(H264FullSliceFixture.WidthMacroblocks + 1, H264FullSliceFixture.FrameRows, true)]
    [Arguments(H264FullSliceFixture.WidthMacroblocks, H264FullSliceFixture.FrameRows - 3, true)]
    [Arguments(H264FullSliceFixture.WidthMacroblocks, H264FullSliceFixture.FrameRows, false)]
    public async Task Find_WhereTheReferenceHasNoUsableMacroblock_IsStill(int width, int rows, bool inter)
    {
        var sequence = H264FullSliceFixture.Sequence(false, false);
        var slice = H264FullSliceFixture.NewSlice(sequence, H264FullSliceFixture.NewFrame(CurrentIdentifier, true, false), H264FullStructure.Frame, true);
        slice.Macroblock.Address = H264FullSliceFixture.WidthMacroblocks + 1;
        var reference = H264FullSliceFixture.NewFrame(ReferenceIdentifier, true, false, width, rows);
        if (inter)
        {
            H264FullSliceFixture.FillMotion(reference, TargetPicture);
        }

        H264FullSliceFixture.SetList(slice, 1, H264FullStructure.Frame, reference);
        await Assert.That(H264FullColocated.Find(slice, 0, 0)).IsEqualTo(H264FullColocated.Still);
    }

    /// <summary>Checks that a block that only predicts from list 1 takes its motion from list 1, and that a block that predicts from neither has none.</summary>
    /// <param name="list0">The list 0 reference index of the co-located block.</param>
    /// <param name="list1">The list 1 reference index of the co-located block.</param>
    /// <param name="expected">The reference index the partition has.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, 0)]
    [Arguments(-1, 1, 1)]
    [Arguments(-1, -1, -1)]
    public async Task Find_ChoosesTheListTheColocatedBlockUsed(int list0, int list1, int expected)
    {
        var sequence = H264FullSliceFixture.Sequence(false, false);
        var slice = H264FullSliceFixture.NewSlice(sequence, H264FullSliceFixture.NewFrame(CurrentIdentifier, true, false), H264FullStructure.Frame, true);
        slice.Macroblock.Address = 1;
        var reference = H264FullSliceFixture.NewFrame(ReferenceIdentifier, true, false);
        H264FullSliceFixture.FillMotion(reference, TargetPicture);
        var picture = reference.PicturesOf(0)[(int)H264FullStructure.Frame];
        Array.Fill(picture.ReferenceIndices[0], (sbyte)list0);
        Array.Fill(picture.ReferenceIndices[1], (sbyte)list1);
        H264FullSliceFixture.SetList(slice, 1, H264FullStructure.Frame, reference);
        await Assert.That(H264FullColocated.Find(slice, 0, 0).Reference).IsEqualTo(expected);
    }

    /// <summary>Makes the slice and the reference frame of an arrangement.</summary>
    /// <param name="layout">The arrangement.</param>
    /// <returns>The slice and the reference frame.</returns>
    internal static (H264FullSlice Slice, H264FullFrame Reference) Build(Layout layout)
    {
        var sequence = H264FullSliceFixture.Sequence(true, layout.Mbaff);
        var current = H264FullSliceFixture.NewFrame(CurrentIdentifier, layout.Structure == H264FullStructure.Frame, layout.Mbaff);
        var slice = H264FullSliceFixture.NewSlice(sequence, current, layout.Structure, true);
        slice.Macroblock.Address = layout.Address;
        slice.Macroblock.Field = layout.MacroblockField;
        slice.Macroblock.IsBottom = layout.MacroblockBottom;
        var reference = H264FullSliceFixture.NewFrame(ReferenceIdentifier, layout.ReferenceAsFrame, layout.ReferenceMbaff);
        H264FullSliceFixture.FillMotion(reference, TargetPicture);
        if (layout.PairsAreField)
        {
            H264FullSliceFixture.MakePairsField(reference);
        }

        if (layout.TopFieldCloser)
        {
            H264FullSliceFixture.MakeTopFieldCloser(slice, reference);
        }

        var entry = layout.Structure == H264FullStructure.Frame ? H264FullStructure.Frame : H264FullStructure.Bottom;
        H264FullSliceFixture.SetList(slice, 1, entry, reference);
        return (slice, reference);
    }

    /// <summary>An arrangement of the current picture and its reference, and where the co-located partition is.</summary>
    /// <param name="Structure">The picture of the current frame that the slice belongs to.</param>
    /// <param name="Mbaff">Whether the current frame holds macroblock pairs.</param>
    /// <param name="MacroblockField">Whether the current macroblock is field coded.</param>
    /// <param name="MacroblockBottom">Whether the current macroblock is the bottom one of its pair.</param>
    /// <param name="ReferenceAsFrame">Whether the reference frame was coded as a frame.</param>
    /// <param name="ReferenceMbaff">Whether the reference frame holds macroblock pairs.</param>
    /// <param name="PairsAreField">Whether the pairs of the reference frame are field coded.</param>
    /// <param name="Address">The address of the current macroblock.</param>
    /// <param name="LumaY">The row of the block inside the macroblock.</param>
    /// <param name="ExpectedAddress">The address of the macroblock where the co-located partition lies.</param>
    /// <param name="ExpectedScale">How the vertical motion relates to the current macroblock.</param>
    /// <param name="TopFieldCloser">Whether the top field of the reference is the closer one in output order.</param>
    internal sealed record Layout(
        H264FullStructure Structure,
        bool Mbaff,
        bool MacroblockField,
        bool MacroblockBottom,
        bool ReferenceAsFrame,
        bool ReferenceMbaff,
        bool PairsAreField,
        int Address,
        int LumaY,
        int ExpectedAddress,
        int ExpectedScale,
        bool TopFieldCloser = false);
}
