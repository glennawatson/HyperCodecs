// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks picture order counts of types 1 and 2 on the edges of their rules: pictures that are not references, frame numbers that wrap, lost frames and fields.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The bits of a frame number that make it wrap after four frames.</summary>
    private const int WrappingFrameNumberBits = 2;

    /// <summary>The picture order count type that follows a cycle of offsets.</summary>
    private const int CycleOrderType = 1;

    /// <summary>The frame number after which a two bit frame number wraps to 0.</summary>
    private const int LastWrappingFrame = 3;

    /// <summary>The number of frames of the sequences that wrap.</summary>
    private const int WrappingFrames = 5;

    /// <summary>Checks that a picture that is not a reference gets a count of its own in the types that count frames, so the output keeps its place.</summary>
    /// <param name="orderType">The picture order count type, 1 or 2.</param>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CycleOrderType, true)]
    [Arguments(CycleOrderType, false)]
    [Arguments(LastOrderType, true)]
    [Arguments(LastOrderType, false)]
    public async Task OrderType_PictureThatIsNotAReference_StillDecodes(int orderType, bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = orderType;
        sequenceParameterSet.OffsetsForReferenceFrames.Add(CycleOffset);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, 0, SeedB, referenceIndicator: 0),
            IntraFrame(sequenceParameterSet, pictureParameterSet, TwoFrames, 0, SeedC));

        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
    }

    /// <summary>Checks that count type 1 with no offsets in its cycle counts every picture as the first.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task OrderType1_WithAnEmptyCycle_StillDecodes(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = CycleOrderType;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, 0, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, TwoFrames, 0, SeedC, referenceIndicator: 0));

        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
    }

    /// <summary>Checks that the frame number offset grows when the frame number wraps, for the types that count frames.</summary>
    /// <param name="orderType">The picture order count type, 1 or 2.</param>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CycleOrderType, true)]
    [Arguments(CycleOrderType, false)]
    [Arguments(LastOrderType, true)]
    [Arguments(LastOrderType, false)]
    public async Task OrderType_WhenTheFrameNumberWraps_KeepsDecodingOrder(int orderType, bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = orderType;
        sequenceParameterSet.FrameNumberBits = WrappingFrameNumberBits;
        sequenceParameterSet.OffsetsForReferenceFrames.Add(CycleOffset);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var pictures = new List<byte[][]> { IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA) };
        for (var frame = 1; frame < WrappingFrames; frame++)
        {
            pictures.Add(WrappedIntraFrame(sequenceParameterSet, pictureParameterSet, frame % (LastWrappingFrame + 1), SeedB + frame));
        }

        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, [.. pictures]);

        await Assert.That(frames).Count().IsEqualTo(WrappingFrames);
        await Assert.That(ImageOf(sequenceParameterSet, SeedB + WrappingFrames - 1).Matches(frames[WrappingFrames - 1])).IsTrue();
    }

    /// <summary>Checks that lost frames get counts of their own, in every type, when the frame numbers skip.</summary>
    /// <param name="orderType">The picture order count type: 0, 1 or 2.</param>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, true)]
    [Arguments(0, false)]
    [Arguments(CycleOrderType, true)]
    [Arguments(CycleOrderType, false)]
    [Arguments(LastOrderType, true)]
    [Arguments(LastOrderType, false)]
    public async Task OrderType_LostFrames_AreGivenCounts(int orderType, bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = orderType;
        sequenceParameterSet.GapsAllowed = true;
        sequenceParameterSet.MaxReferenceFrames = TwoFrames;
        sequenceParameterSet.OffsetsForReferenceFrames.Add(CycleOffset);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, LateOrder, SeedB));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
    }

    /// <summary>Checks that the fields of a frame get their counts from the cycle of offsets in types 1 and 2.</summary>
    /// <param name="orderType">The picture order count type, 1 or 2.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CycleOrderType)]
    [Arguments(LastOrderType)]
    public async Task OrderType_FieldPictures_GetCountsForEachField(int orderType)
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        sequenceParameterSet.OrderType = orderType;
        sequenceParameterSet.OffsetsForReferenceFrames.Add(CycleOffset);
        sequenceParameterSet.OffsetForTopToBottom = 1;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FieldMacroblocks);
        var top = new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var bottom = new H264TestSlice { FieldPicture = true, BottomField = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var next = new H264TestSlice { FrameNumber = 1, FieldPicture = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, top, bottom, next);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
    }

    /// <summary>Checks that a slice that differs from the one before it only in a delta of the picture order count starts a new picture.</summary>
    /// <param name="orderType">The picture order count type, 0 or 1.</param>
    /// <param name="which">Which delta differs: 0 for delta_pic_order_cnt_bottom or the first delta of type 1, 1 for the second delta of type 1.</param>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0, true)]
    [Arguments(0, 0, false)]
    [Arguments(CycleOrderType, 0, true)]
    [Arguments(CycleOrderType, 0, false)]
    [Arguments(CycleOrderType, 1, true)]
    [Arguments(CycleOrderType, 1, false)]
    public async Task NewPicture_DifferingOnlyInADeltaCount_IsASeparatePicture(int orderType, int which, bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = orderType;
        sequenceParameterSet.OffsetsForReferenceFrames.Add(CycleOffset);
        var pictureParameterSet = new H264TestPictureParameterSet { BottomFieldOrderPresent = true };
        var count = sequenceParameterSet.FrameMacroblocks;
        var first = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, Macroblocks = Seeds(SeedA, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var second = new H264TestSlice
        { FrameNumber = 1, ReferenceIndicator = 0, Macroblocks = Seeds(SeedB, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var third = new H264TestSlice
        {
            FrameNumber = 1,
            ReferenceIndicator = 0,
            DeltaOrderBottom = orderType == 0 ? 1 : 0,
            DeltaOrderZero = orderType == CycleOrderType && which == 0 ? 1 : 0,
            DeltaOrderOne = which,
            Macroblocks = Seeds(SeedC, count),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, first, second, third);

        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
    }

    /// <summary>Makes the NAL units of a non-IDR I frame, which has the frame number 0 after a wrap.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frameNumber">The frame number.</param>
    /// <param name="seed">The seed of the first macroblock.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] WrappedIntraFrame(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, int frameNumber, int seed) =>
        new H264TestSlice { FrameNumber = frameNumber, Macroblocks = Seeds(seed, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
}
