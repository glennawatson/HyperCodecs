// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks the refusals of inter prediction in the full engine.</summary>
public sealed class H264FullInterTests
{
    /// <summary>The luma weight of the table entry.</summary>
    private const int LumaWeight = 3;

    /// <summary>The blue chroma weight of the table entry.</summary>
    private const int BlueWeight = 5;

    /// <summary>The red chroma weight of the table entry.</summary>
    private const int RedWeight = 7;

    /// <summary>The identity of the frame being decoded.</summary>
    private const int CurrentIdentifier = 1;

    /// <summary>Checks that a macroblock that names no reference picture in either list is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_WithoutAReferenceInEitherList_IsRefused()
    {
        var slice = NewSlice();
        await Assert.That(() => H264FullInter.Predict(slice)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a macroblock that refers to a picture that is missing from the list is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Predict_FromAMissingPicture_IsRefused()
    {
        var slice = NewSlice();
        Array.Fill(slice.Picture.ReferenceIndices[0], (sbyte)0);
        H264FullSliceFixture.SetList(slice, 0, H264FullStructure.Frame, [null]);
        await Assert.That(() => H264FullInter.Predict(slice)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an index beyond the weight table picks the default weight and offset, and that each colour plane picks its own.</summary>
    /// <param name="index">The index in the weight table.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="expectedWeight">The weight that is picked.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, LumaWeight)]
    [Arguments(0, 1, BlueWeight)]
    [Arguments(0, 2, RedWeight)]
    [Arguments(1, 0, 0)]
    public async Task Pick_ChoosesThePlaneEntryOrTheDefault(int index, int plane, int expectedWeight)
    {
        H264Weight[] table = [new(LumaWeight, 1, BlueWeight, 1, RedWeight, 1, true, true)];
        H264FullInter.Pick(table, index, plane, NewSlice(), out var weight, out _);
        await Assert.That(weight).IsEqualTo(expectedWeight);
    }

    /// <summary>Makes a slice of a progressive stream whose first macroblock is being predicted.</summary>
    /// <returns>The slice.</returns>
    private static H264FullSlice NewSlice()
    {
        var sequence = H264FullSliceFixture.Sequence(false, false);
        return H264FullSliceFixture.NewSlice(sequence, H264FullSliceFixture.NewFrame(CurrentIdentifier, true, false), H264FullStructure.Frame, false);
    }
}
