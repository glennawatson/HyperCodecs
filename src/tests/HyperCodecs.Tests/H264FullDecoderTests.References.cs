// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks picture order counts, reference marking and reference lists.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The seed base of the first picture of a sequence.</summary>
    private const int SeedA = 10;

    /// <summary>The seed base of the second picture of a sequence.</summary>
    private const int SeedB = 30;

    /// <summary>The seed base of the third picture of a sequence.</summary>
    private const int SeedC = 50;

    /// <summary>The seed base of the fourth picture of a sequence.</summary>
    private const int SeedD = 70;

    /// <summary>The order count least significant bits that put a picture after the others.</summary>
    private const int LateOrder = 8;

    /// <summary>The order count least significant bits that put a picture between two others.</summary>
    private const int MiddleOrder = 4;

    /// <summary>The frame number of the third picture.</summary>
    private const int ThirdFrame = 2;

    /// <summary>The number of macroblocks in a macroblock pair.</summary>
    private const int PairSize = 2;

    /// <summary>The number of frames in a sequence of two pictures.</summary>
    private const int TwoFrames = 2;

    /// <summary>The number of frames in a sequence of three pictures.</summary>
    private const int ThreeFrames = 3;

    /// <summary>The picture order count type that numbers pictures in decoding order.</summary>
    private const int LastOrderType = 2;

    /// <summary>The offset of each frame in the cycle of picture order count type 1.</summary>
    private const int CycleOffset = 2;

    /// <summary>The coded difference that reaches the oldest of three reference pictures.</summary>
    private const int OldestOfThree = 2;

    /// <summary>The frame number of the fourth picture.</summary>
    private const int FourthFrame = 3;

    /// <summary>The log2 of the range of order count least significant bits that makes the counts wrap quickly.</summary>
    private const int SmallOrderBits = 4;

    /// <summary>The least significant bits of a picture shortly before the wrap.</summary>
    private const int BeforeWrap = 14;

    /// <summary>The least significant bits of a picture shortly after the wrap.</summary>
    private const int AfterWrap = 2;

    /// <summary>Checks that pictures are output in picture order count order, not in decoding order.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Output_FollowsThePictureOrderCount(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, LateOrder, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, MiddleOrder, SeedC));

        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[0])).IsTrue();
        await Assert.That(ImageOf(sequenceParameterSet, SeedC).Matches(frames[1])).IsTrue();
        await Assert.That(ImageOf(sequenceParameterSet, SeedB).Matches(frames[2])).IsTrue();
    }

    /// <summary>Checks that the most significant bits of the picture order count follow the least significant bits when they wrap.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Output_WhenTheOrderCountWraps_KeepsDecodingOrder(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderBits = SmallOrderBits;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, LateOrder, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, BeforeWrap, SeedC),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, AfterWrap, SeedD));

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
        await Assert.That(ImageOf(sequenceParameterSet, SeedC).Matches(frames[2])).IsTrue();
        await Assert.That(ImageOf(sequenceParameterSet, SeedD).Matches(frames[FourthFrame])).IsTrue();
    }

    /// <summary>Checks that picture order count type 2 outputs in decoding order.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task OrderType2_OutputsInDecodingOrder(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = LastOrderType;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, 0, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, 0, SeedC));

        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
        await Assert.That(ImageOf(sequenceParameterSet, SeedB).Matches(frames[1])).IsTrue();
        await Assert.That(ImageOf(sequenceParameterSet, SeedC).Matches(frames[2])).IsTrue();
    }

    /// <summary>Checks that picture order count type 1 builds the counts from the cycle of offsets.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task OrderType1_UsesTheCycleOfOffsets(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = 1;
        sequenceParameterSet.OffsetsForReferenceFrames.AddRange([CycleOffset, CycleOffset]);
        sequenceParameterSet.OffsetForNonReference = -1;
        sequenceParameterSet.OffsetForTopToBottom = 1;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, 0, SeedC, referenceIndicator: 0);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, 0, SeedB),
            third);

        // The picture that is not a reference gets the count 1, which is before the count 2 of the frame decoded before it.
        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
        await Assert.That(ImageOf(sequenceParameterSet, SeedC).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that picture order count type 1 reads the delta counts of the slice header.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task OrderType1_WithDeltas_OrdersByTheDeltas(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.OrderType = 1;
        sequenceParameterSet.OffsetsForReferenceFrames.Add(1);
        var pictureParameterSet = new H264TestPictureParameterSet { BottomFieldOrderPresent = true };
        var late = new H264TestSlice
        { FrameNumber = 1, DeltaOrderZero = LateOrder, DeltaOrderOne = 1, Macroblocks = Seeds(SeedB, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var early = new H264TestSlice
        { FrameNumber = ThirdFrame, DeltaOrderZero = -1, Macroblocks = Seeds(SeedC, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA), late, early);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame);
    }

    /// <summary>Checks that a gap in the frame numbers, when allowed, makes up the lost frames and decoding goes on.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FrameNumberGap_WhenAllowed_DecodingGoesOn(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.GapsAllowed = true;
        sequenceParameterSet.MaxReferenceFrames = TwoFrames;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, LateOrder, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame + 1, LateOrder + MiddleOrder, SeedC));

        await Assert.That(frames).Count().IsEqualTo(FourthFrame);
        await Assert.That(ImageOf(sequenceParameterSet, SeedB).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that a gap in the frame numbers makes up a lost frame that stays in the reference lists.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FrameNumberGap_WithManyLostFrames_StillDecodes(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        sequenceParameterSet.GapsAllowed = true;
        sequenceParameterSet.MaxReferenceFrames = 1;
        sequenceParameterSet.FrameNumberBits = SmallOrderBits + 1;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame + MiddleOrder, LateOrder, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame + MiddleOrder + 1, LateOrder + MiddleOrder, SeedC));

        await Assert.That(frames).Count().IsEqualTo(FourthFrame);
    }

    /// <summary>Checks that a gap in the frame numbers is an error when gaps are not allowed.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FrameNumberGap_WhenNotAllowed_IsNotAnError(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, LateOrder, SeedB));

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
    }

    /// <summary>Checks that a skipped P frame copies the first picture of its reference list.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PredictedFrame_Skipped_CopiesTheNewestReference(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB),
            SkippedFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder));

        await Assert.That(frames).Count().IsEqualTo(FourthFrame);
        await Assert.That(ImageOf(sequenceParameterSet, SeedB).Matches(frames[2])).IsTrue();
    }

    /// <summary>Checks that a modification command moves an older picture to the front of the list.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PredictedFrame_WithListModification_CopiesTheNamedPicture(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = ThirdFrame,
            OrderLeastSignificantBits = LateOrder,
            Modifications = [H264TestCommand.SubtractShortTerm(1)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB),
            skipped);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame);
        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[2])).IsTrue();
    }

    /// <summary>Checks that a modification command that adds to the picture number reaches a newer picture.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PredictedFrame_WithAddingModification_CopiesTheNamedPicture(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = FourthFrame,
            OrderLeastSignificantBits = LateOrder,
            Modifications = [H264TestCommand.SubtractShortTerm(OldestOfThree), H264TestCommand.AddShortTerm(0)],
            ActiveReferences = TwoFrames,
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB),
            IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC),
            skipped);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[FourthFrame])).IsTrue();
    }

    /// <summary>Checks that an operation that unmarks a short-term picture takes it out of the reference lists.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Marking_UnmarkingAShortTermPicture_RemovesItFromTheLists(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC, marking: [H264TestCommand.UnmarkShortTerm(0)]);
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = FourthFrame,
            OrderLeastSignificantBits = LateOrder + MiddleOrder,
            ActiveReferences = TwoFrames,
            Modifications = [H264TestCommand.SubtractShortTerm(OldestOfThree)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB),
            third,
            skipped);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[FourthFrame])).IsTrue();
    }

    /// <summary>Checks that a long-term picture is found by its long-term picture number.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Marking_ALongTermPicture_IsFoundByItsLongTermPictureNumber(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC, marking: [H264TestCommand.SetLongTermIndexCount(1), H264TestCommand.ShortToLongTerm(0, 0)]);
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = FourthFrame,
            OrderLeastSignificantBits = LateOrder + MiddleOrder,
            Modifications = [H264TestCommand.ByLongTermNumber(0)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB),
            third,
            skipped);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
        await Assert.That(ImageOf(sequenceParameterSet, SeedB).Matches(frames[FourthFrame])).IsTrue();
    }

    /// <summary>Checks that the operations that move pictures between the long-term and short-term sets all decode.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Marking_EveryOperation_Decodes(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var second = IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB, marking: [H264TestCommand.SetLongTermIndexCount(TwoFrames), H264TestCommand.ShortToLongTerm(0, 1)]);
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC, marking: [H264TestCommand.UnmarkLongTerm(1), H264TestCommand.CurrentToLongTerm(0)]);
        var fourth = IntraFrame(sequenceParameterSet, pictureParameterSet, FourthFrame, LateOrder + MiddleOrder, SeedD, marking: [H264TestCommand.SetLongTermIndexCount(0)]);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA), second, third, fourth);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
    }

    /// <summary>Checks that the operation that resets the memory makes the picture the first of a new sequence.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Marking_ResetOperation_StartsANewSequence(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var third = IntraFrame(sequenceParameterSet, pictureParameterSet, ThirdFrame, LateOrder, SeedC, marking: [H264TestCommand.ClearAll()]);
        var fourth = IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedD);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB),
            third,
            fourth);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
        await Assert.That(ImageOf(sequenceParameterSet, SeedC).Matches(frames[2])).IsTrue();
    }

    /// <summary>Checks that a stream that names a picture that is no longer a reference is an error.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PredictedFrame_NamingAMissingPicture_Throws(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            Modifications = [H264TestCommand.SubtractShortTerm(FourthFrame)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);

        await Assert.That(
            () => H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA), skipped)).Throws<InvalidDataException>();
    }

    /// <summary>Makes the NAL units of an I frame.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frameNumber">The frame number; 0 makes it an IDR picture.</param>
    /// <param name="order">The order count least significant bits.</param>
    /// <param name="seed">The seed of the first macroblock.</param>
    /// <param name="referenceIndicator">The nal_ref_idc.</param>
    /// <param name="marking">The memory management control operations.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] IntraFrame(
        H264TestSequenceParameterSet sequenceParameterSet,
        H264TestPictureParameterSet pictureParameterSet,
        int frameNumber,
        int order,
        int seed,
        int referenceIndicator = 1,
        H264TestCommand[]? marking = null) =>
        new H264TestSlice
        {
            IsInstantaneousDecodingRefresh = frameNumber == 0,
            FrameNumber = frameNumber,
            OrderLeastSignificantBits = order,
            ReferenceIndicator = referenceIndicator,
            Marking = marking ?? [],
            Macroblocks = Seeds(seed, sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);

    /// <summary>Makes the NAL units of a P frame whose macroblocks are all skipped.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frameNumber">The frame number.</param>
    /// <param name="order">The order count least significant bits.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] SkippedFrame(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, int frameNumber, int order) =>
        new H264TestSlice
    { Type = H264TestSlice.PredictedType, FrameNumber = frameNumber, OrderLeastSignificantBits = order, Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks) }
        .Build(sequenceParameterSet, pictureParameterSet);

    /// <summary>Makes the picture an I frame written with a seed decodes to.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="seed">The seed of the first macroblock.</param>
    /// <returns>The picture.</returns>
    private static H264TestImage ImageOf(H264TestSequenceParameterSet sequenceParameterSet, int seed)
    {
        var image = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < sequenceParameterSet.FrameMacroblocks; index++)
        {
            image.PutFrameMacroblock(seed + index, index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks);
        }

        return image;
    }
}
