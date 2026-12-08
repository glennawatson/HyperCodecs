// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks direct prediction of skipped B macroblocks in progressive streams for both engines, with and without 8x8 inference, from long-term references and from B references.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The number of macroblocks in a repeat of the pattern of the picture the direct macroblocks look at.</summary>
    private const int PatternLength = 3;

    /// <summary>The picture order count least significant bits of the P picture that follows the B pictures.</summary>
    private const int FarOrder = 24;

    /// <summary>The picture order count least significant bits of a B picture that comes before the B reference.</summary>
    private const int BeforeReferenceOrder = 12;

    /// <summary>The frame number of the last picture of the sequences with a B reference.</summary>
    private const int LastFrame = 3;

    /// <summary>The sample value that averaging the two flat references gives.</summary>
    private const int AverageValue = 80;

    /// <summary>Checks that skipped macroblocks of a B picture average their two references, whatever the co-located picture holds.</summary>
    /// <param name="full">Whether the full engine decodes the stream; otherwise the fast engine does.</param>
    /// <param name="spatial">Whether the direct prediction is spatial rather than temporal.</param>
    /// <param name="inference">Whether direct prediction works on 8x8 blocks.</param>
    /// <param name="longTerm">Whether the first picture is a long-term reference.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, true, false)]
    [Arguments(false, true, false, false)]
    [Arguments(false, false, true, false)]
    [Arguments(false, false, false, false)]
    [Arguments(false, false, true, true)]
    [Arguments(false, false, false, true)]
    [Arguments(false, true, true, true)]
    [Arguments(true, true, true, false)]
    [Arguments(true, true, false, false)]
    [Arguments(true, false, true, false)]
    [Arguments(true, false, false, false)]
    [Arguments(true, false, true, true)]
    [Arguments(true, false, false, true)]
    [Arguments(true, true, true, true)]
    public async Task BidirectionalFrame_DirectMacroblocks_AverageTheReferences(bool full, bool spatial, bool inference, bool longTerm)
    {
        var sequenceParameterSet = full ? ExtendedSequenceParameterSet() : new H264TestSequenceParameterSet();
        sequenceParameterSet.DirectEightByEightInference = inference;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var count = sequenceParameterSet.FrameMacroblocks;
        var intra = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, LongTermReference = longTerm, Macroblocks = FlatSeeds(EarlierValue, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var predicted = new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = LaterOrder, Macroblocks = MixedPatterns(count) }.Build(sequenceParameterSet, pictureParameterSet);
        var bidirectional = SkippedBidirectional(sequenceParameterSet, pictureParameterSet, AfterTwoFrames, BetweenOrder, 0, spatial);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, intra, predicted, bidirectional);

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames + 1);
        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < count; index++)
        {
            var value = MixedPatterns(count)[index] == H264TestSlice.FlatBase + LaterValue ? AverageValue : EarlierValue;
            expected.PutFrameMacroblock(H264TestSlice.FlatBase + value, index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks);
        }

        await Assert.That(expected.Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that skipped macroblocks can take their motion from a B reference picture that predicts from list 1 alone.</summary>
    /// <param name="full">Whether the full engine decodes the stream; otherwise the fast engine does.</param>
    /// <param name="spatial">Whether the direct prediction is spatial rather than temporal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(true, false)]
    public async Task BidirectionalFrame_DirectMacroblocks_FollowABidirectionalReference(bool full, bool spatial)
    {
        var sequenceParameterSet = full ? ExtendedSequenceParameterSet() : new H264TestSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var count = sequenceParameterSet.FrameMacroblocks;
        var intra = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(EarlierValue, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var predicted = new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = FarOrder, Macroblocks = FlatSeeds(LaterValue, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var reference = new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = AfterTwoFrames,
            OrderLeastSignificantBits = LaterOrder,
            Macroblocks = [.. Enumerable.Repeat(H264TestSlice.BidirectionalList1, count)],
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            intra,
            predicted,
            reference,
            SkippedBidirectional(sequenceParameterSet, pictureParameterSet, LastFrame, BeforeReferenceOrder, 0, spatial));

        await Assert.That(frames).Count().IsEqualTo(LastFrame + 1);
    }

    /// <summary>Makes the macroblocks of a P picture that mixes a predicted macroblock, an intra one and a skipped one.</summary>
    /// <param name="count">The number of macroblocks.</param>
    /// <returns>The macroblocks.</returns>
    private static int[] MixedPatterns(int count)
    {
        var macroblocks = new int[count];
        for (var index = 0; index < count; index++)
        {
            macroblocks[index] = (index % PatternLength) switch
            {
                0 => H264TestSlice.PredictedList0,
                1 => H264TestSlice.FlatBase + LaterValue,
                _ => H264TestSlice.Skipped,
            };
        }

        return macroblocks;
    }

    /// <summary>Makes the NAL units of a B picture that is not a reference and whose macroblocks are all skipped.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="pictureParameterSet">The picture parameter set.</param>
    /// <param name="frameNumber">The frame number.</param>
    /// <param name="order">The order count least significant bits.</param>
    /// <param name="referenceIndicator">The nal_ref_idc.</param>
    /// <param name="spatial">Whether skipped macroblocks use spatial direct prediction.</param>
    /// <returns>The NAL units.</returns>
    private static byte[][] SkippedBidirectional(
        H264TestSequenceParameterSet sequenceParameterSet,
        H264TestPictureParameterSet pictureParameterSet,
        int frameNumber,
        int order,
        int referenceIndicator,
        bool spatial) =>
        new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = frameNumber,
            OrderLeastSignificantBits = order,
            ReferenceIndicator = referenceIndicator,
            DirectSpatial = spatial,
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
}
