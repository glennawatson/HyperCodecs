// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks B slices: how their reference lists are built and what their skipped macroblocks predict.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The picture order count least significant bits of the later reference in the B tests.</summary>
    private const int LaterOrder = 16;

    /// <summary>The picture order count least significant bits of the B picture that sits between the references.</summary>
    private const int BetweenOrder = 8;

    /// <summary>The picture order count least significant bits of a B picture after every reference.</summary>
    private const int AfterOrder = 24;

    /// <summary>The frame number of a B picture that follows two reference pictures.</summary>
    private const int AfterTwoFrames = 2;

    /// <summary>Checks that a B frame between two references predicts from the nearest one on each side.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <param name="spatial">Whether skipped macroblocks use spatial direct prediction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task BidirectionalFrame_BetweenReferences_AveragesTheNearestOnEachSide(bool interlaced, bool spatial)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            PredictedIntraFrame(sequenceParameterSet, pictureParameterSet, 1, LaterOrder, SeedB),
            BidirectionalFrame(sequenceParameterSet, pictureParameterSet, AfterTwoFrames, BetweenOrder, spatial: spatial));

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames + 1);
        await Assert.That(H264TestImage.Average(ImageOf(sequenceParameterSet, SeedA), ImageOf(sequenceParameterSet, SeedB)).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that when every reference is before a B frame the second list starts with its first two entries swapped.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BidirectionalFrame_AfterEveryReference_SwapsTheFirstTwoOfList1(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            PredictedIntraFrame(sequenceParameterSet, pictureParameterSet, 1, BetweenOrder, SeedB),
            BidirectionalFrame(sequenceParameterSet, pictureParameterSet, AfterTwoFrames, AfterOrder));

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames + 1);
        await Assert.That(H264TestImage.Average(ImageOf(sequenceParameterSet, SeedA), ImageOf(sequenceParameterSet, SeedB)).Matches(frames[AfterTwoFrames])).IsTrue();
    }

    /// <summary>Checks that a B frame with one reference uses it for both lists, as the lists cannot be told apart.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BidirectionalFrame_WithOneReference_UsesItForBothLists(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            BidirectionalFrame(sequenceParameterSet, pictureParameterSet, 1, BetweenOrder));

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames);
        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that the modification commands of list 1 pick the picture the B frame predicts from.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BidirectionalFrame_WithListModifications_PredictsFromTheNamedPictures(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var between = new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = FourthFrame,
            OrderLeastSignificantBits = AfterOrder,
            ReferenceIndicator = 0,
            ActiveReferences = 1,
            ActiveReferencesList1 = 1,
            Modifications = [H264TestCommand.SubtractShortTerm(0)],
            ModificationsList1 = [H264TestCommand.SubtractShortTerm(1)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            PredictedIntraFrame(sequenceParameterSet, pictureParameterSet, 1, BetweenOrder, SeedB),
            PredictedIntraFrame(sequenceParameterSet, pictureParameterSet, AfterTwoFrames, LaterOrder, SeedC),
            between);

        await Assert.That(frames).Count().IsEqualTo(FourthFrame + 1);
        await Assert.That(H264TestImage.Average(ImageOf(sequenceParameterSet, SeedC), ImageOf(sequenceParameterSet, SeedB)).Matches(frames[FourthFrame])).IsTrue();
    }

    /// <summary>Checks that a B frame can use a long-term picture, which follows the short-term pictures in both lists.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BidirectionalFrame_WithALongTermReference_ListsItAfterTheShortTermOnes(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var intra = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, LongTermReference = true, Macroblocks = Seeds(SeedA, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            intra,
            PredictedIntraFrame(sequenceParameterSet, pictureParameterSet, 1, LaterOrder, SeedB),
            BidirectionalFrame(sequenceParameterSet, pictureParameterSet, AfterTwoFrames, BetweenOrder));

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames + 1);
        await Assert.That(H264TestImage.Average(ImageOf(sequenceParameterSet, SeedB), ImageOf(sequenceParameterSet, SeedA)).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that an IDR picture marked long-term can be named by its long-term picture number, and that naming one that is not there is an error.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PredictedFrame_NamingTheLongTermInstantaneousDecodingRefresh_CopiesIt(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var intra = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, LongTermReference = true, Macroblocks = Seeds(SeedA, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = 1,
            OrderLeastSignificantBits = BetweenOrder,
            Modifications = [H264TestCommand.ByLongTermNumber(0)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var missing = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = 1,
            OrderLeastSignificantBits = BetweenOrder,
            Modifications = [H264TestCommand.ByLongTermNumber(FourthFrame)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, intra, skipped);

        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[1])).IsTrue();
        await Assert.That(() => H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, intra, missing)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that commands beyond the length of a list are ignored.</summary>
    /// <param name="interlaced">Whether to run the full engine.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PredictedFrame_WithMoreCommandsThanPlaces_IgnoresTheRest(bool interlaced)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet();
        var skipped = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = AfterTwoFrames,
            OrderLeastSignificantBits = LaterOrder,
            ActiveReferences = 1,
            Modifications = [H264TestCommand.SubtractShortTerm(1), H264TestCommand.SubtractShortTerm(0)],
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            IntraFrame(sequenceParameterSet, pictureParameterSet, 1, BetweenOrder, SeedB),
            skipped);

        await Assert.That(ImageOf(sequenceParameterSet, SeedA).Matches(frames[AfterTwoFrames])).IsTrue();
    }

    /// <summary>Makes the NAL units of a P frame whose macroblocks are all I_PCM.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frameNumber">The frame number.</param>
    /// <param name="order">The order count least significant bits.</param>
    /// <param name="seed">The seed of the first macroblock.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] PredictedIntraFrame(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, int frameNumber, int order, int seed) =>
        new H264TestSlice
    { Type = H264TestSlice.PredictedType, FrameNumber = frameNumber, OrderLeastSignificantBits = order, Macroblocks = Seeds(seed, sequenceParameterSet.FrameMacroblocks) }
        .Build(sequenceParameterSet, pictureParameterSet);

    /// <summary>Makes the NAL units of a B frame that is not a reference and whose macroblocks are all skipped.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frameNumber">The frame number.</param>
    /// <param name="order">The order count least significant bits.</param>
    /// <param name="spatial">Whether skipped macroblocks use spatial direct prediction.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] BidirectionalFrame(H264TestSequenceParameterSet sequenceParameterSet, H264TestPictureParameterSet pictureParameterSet, int frameNumber, int order, bool spatial = true) =>
        new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = frameNumber,
            OrderLeastSignificantBits = order,
            ReferenceIndicator = 0,
            DirectSpatial = spatial,
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
}
