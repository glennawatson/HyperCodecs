// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks long-term references: several at once in the lists, a long-term index that moves to another picture, and long-term fields.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The number of frames that carry a picture of the long-term sequences.</summary>
    private const int FiveFrames = 5;

    /// <summary>The frame number of the fifth picture.</summary>
    private const int FifthFrame = 4;

    /// <summary>The order count least significant bits of a picture between the third and the fourth.</summary>
    private const int BeforeFourthOrder = 10;

    /// <summary>The order count least significant bits of the fourth picture of a sequence.</summary>
    private const int FourthOrder = 12;

    /// <summary>The long-term picture number of a long-term field of the opposite parity to the field being decoded.</summary>
    private const int OppositeFieldNumber = 0;

    /// <summary>Checks that a sequence that keeps only long-term frames still decodes, with nothing for the sliding window to remove.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SlidingWindow_WithOnlyLongTermFrames_KeepsThemAndGoesOn(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.MaxReferenceFrames = 1;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var first = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, LongTermReference = true, Macroblocks = Seeds(SeedA, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, first, IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
    }

    /// <summary>Checks that the lists of P and B slices put several long-term frames in the order of their long-term indices.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Lists_WithSeveralLongTermFrames_FollowTheLongTermIndices(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var second = IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB, marking: [H264TestCommand.SetLongTermIndexCount(TwoFrames), H264TestCommand.ShortToLongTerm(0, 1)]);
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC, marking: [H264TestCommand.ShortToLongTerm(0, 0)]);
        var bidirectional = new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = FifthFrame,
            ReferenceIndicator = 0,
            OrderLeastSignificantBits = BeforeFourthOrder,
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            second,
            third,
            SkippedFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, FourthOrder),
            bidirectional);

        await Assert.That(frames).Count().IsEqualTo(FiveFrames);
    }

    /// <summary>Checks that giving a long-term index to a picture takes it from the picture that held it.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Marking_ALongTermIndexInUse_MovesToTheNewPicture(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var second = IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB, marking: [H264TestCommand.SetLongTermIndexCount(1), H264TestCommand.ShortToLongTerm(0, 0)]);
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC, marking: [H264TestCommand.ShortToLongTerm(0, 0)]);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            second,
            third,
            SkippedFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, FourthOrder));

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
    }

    /// <summary>Checks that a field of the opposite parity can be named by its long-term picture number.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Marking_ALongTermField_IsFoundByItsLongTermPictureNumber()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FieldMacroblocks);
        var top = new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var bottom = new H264TestSlice { FieldPicture = true, BottomField = true, OrderLeastSignificantBits = 1, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var markTop = new H264TestSlice
        {
            FrameNumber = 1,
            FieldPicture = true,
            OrderLeastSignificantBits = MiddleOrder,
            Marking = [H264TestCommand.SetLongTermIndexCount(1), H264TestCommand.ShortToLongTerm(1, 0)],
            Macroblocks = seeds,
        }.Build(sequenceParameterSet, pictureParameterSet);
        var predictBottom = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = 1,
            FieldPicture = true,
            BottomField = true,
            OrderLeastSignificantBits = MiddleOrder + 1,
            Modifications = [H264TestCommand.ByLongTermNumber(OppositeFieldNumber)],
            Macroblocks = SkippedSeeds(FieldMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, top, bottom, markTop, predictBottom);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
    }
}
