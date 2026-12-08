// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks reference lists and reference marking of pictures coded as fields. Every field is flat, so the value of a line says which field it was copied from.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The flat value of the top field of the first frame.</summary>
    private const int FirstTop = 100;

    /// <summary>The flat value of the bottom field of the first frame.</summary>
    private const int FirstBottom = 120;

    /// <summary>The flat value of the top field of the second frame when it is coded rather than copied.</summary>
    private const int SecondTop = 140;

    /// <summary>The coded difference that reaches the field two steps back in picture number order.</summary>
    private const int TwoFieldsBack = 2;

    /// <summary>Checks that a modification command picks a field of the right parity by its picture number.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FieldPictures_WithListModification_CopyTheNamedFields()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            FlatField(sequenceParameterSet, pictureParameterSet, new(true, false, FirstTop, 0, null)),
            FlatField(sequenceParameterSet, pictureParameterSet, new(false, true, FirstBottom, 0, null)),
            SkippedField(sequenceParameterSet, pictureParameterSet, new(false, TwoFieldsBack, [H264TestCommand.SubtractShortTerm(TwoFieldsBack)])),
            SkippedField(sequenceParameterSet, pictureParameterSet, new(true, TwoFieldsBack, [H264TestCommand.SubtractShortTerm(TwoFieldsBack)])));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(TopLineOf(frames[1])).IsEqualTo(FirstBottom);
        await Assert.That(BottomLineOf(frames[1])).IsEqualTo(FirstTop);
    }

    /// <summary>Checks that a field that was marked long-term is found by its long-term picture number.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FieldPictures_WithALongTermField_CopyItByItsLongTermNumber()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        H264TestCommand[] makeLong = [H264TestCommand.SetLongTermIndexCount(1), H264TestCommand.ShortToLongTerm(1, 0)];
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            FlatField(sequenceParameterSet, pictureParameterSet, new(true, false, FirstTop, 0, null)),
            FlatField(sequenceParameterSet, pictureParameterSet, new(false, true, FirstBottom, 0, null)),
            FlatField(sequenceParameterSet, pictureParameterSet, new(false, false, SecondTop, 1, makeLong)),
            SkippedField(sequenceParameterSet, pictureParameterSet, new(true, 0, [H264TestCommand.ByLongTermNumber(0)])));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(TopLineOf(frames[1])).IsEqualTo(SecondTop);
        await Assert.That(BottomLineOf(frames[1])).IsEqualTo(FirstTop);
    }

    /// <summary>Gets the flat value of the first line of a frame, which belongs to the top field.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The value of the top field and then of the bottom field.</returns>
    private static int TopLineOf(VideoFrame frame) => frame.Y[0];

    /// <summary>Gets the flat value of the second line of a frame, which belongs to the bottom field.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The value.</returns>
    private static int BottomLineOf(VideoFrame frame) => frame.Y[frame.Width];

    /// <summary>Makes the NAL units of a field of flat macroblocks.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="field">What the field is.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] FlatField(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, FieldKind field) => new H264TestSlice
    {
        IsInstantaneousDecodingRefresh = field.IsFirst,
        FieldPicture = true,
        BottomField = field.IsBottom,
        OrderLeastSignificantBits = (field.FrameNumber == 0 ? 0 : SecondOrder) + (field.IsBottom ? 1 : 0),
        FrameNumber = field.FrameNumber,
        Marking = field.Marking ?? [],
        Macroblocks = [.. Enumerable.Repeat(H264TestSlice.FlatBase + field.Value, FieldMacroblocks)],
    }.Build(sequenceParameterSet, pictureParameterSet);

    /// <summary>Makes the NAL units of a P field whose macroblocks are all skipped.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="field">What the field is; its value is unused.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] SkippedField(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, SkippedFieldKind field) => new H264TestSlice
    {
        Type = H264TestSlice.PredictedType,
        FrameNumber = 1,
        FieldPicture = true,
        BottomField = field.IsBottom,
        OrderLeastSignificantBits = SecondOrder + (field.IsBottom ? 1 : 0),
        ActiveReferences = field.References,
        Modifications = field.Modifications,
        Macroblocks = SkippedSeeds(FieldMacroblocks),
    }.Build(sequenceParameterSet, pictureParameterSet);

    /// <summary>What a flat field is.</summary>
    /// <param name="IsFirst">Whether it is the first field of an IDR frame.</param>
    /// <param name="IsBottom">Whether it is a bottom field.</param>
    /// <param name="Value">The flat sample value.</param>
    /// <param name="FrameNumber">The frame number.</param>
    /// <param name="Marking">The memory management control operations, or <see langword="null"/> for none.</param>
    private readonly record struct FieldKind(bool IsFirst, bool IsBottom, int Value, int FrameNumber, H264TestCommand[]? Marking);

    /// <summary>What a skipped P field is.</summary>
    /// <param name="IsBottom">Whether it is a bottom field.</param>
    /// <param name="References">The number of references the field uses, or 0 for the default.</param>
    /// <param name="Modifications">The list modification commands.</param>
    private readonly record struct SkippedFieldKind(bool IsBottom, int References, H264TestCommand[] Modifications);
}
