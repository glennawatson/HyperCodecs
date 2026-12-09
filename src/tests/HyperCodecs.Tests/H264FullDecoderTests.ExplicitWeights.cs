// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks B slices with explicit weights, which predict from flat reference pictures so the weighted value is known.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The sample value of the first reference picture.</summary>
    private const int EarlierValue = 60;

    /// <summary>The sample value of the second reference picture.</summary>
    private const int LaterValue = 100;

    /// <summary>The log2 of the weight denominators of the tests.</summary>
    private const int WeightDenominator = 1;

    /// <summary>The weight of the first reference of list 0.</summary>
    private const int FirstWeight = 3;

    /// <summary>The offset of the first reference of list 0.</summary>
    private const int FirstOffset = 2;

    /// <summary>The weight of the first reference of list 1.</summary>
    private const int SecondWeight = 3;

    /// <summary>The offset of the first reference of list 1.</summary>
    private const int SecondOffset = 5;

    /// <summary>The value two weighted predictions combine to: (60 * 3 + 100 * 3 + 2) / 4 plus (2 + 5 + 1) / 2.</summary>
    private const int BothValue = 124;

    /// <summary>The value of a prediction from list 0 alone: (60 * 3 + 1) / 2 plus its offset.</summary>
    private const int FirstOnlyValue = 92;

    /// <summary>The value of a prediction from list 1 alone: (100 * 3 + 1) / 2 plus its offset.</summary>
    private const int SecondOnlyValue = 155;

    /// <summary>Checks the weighted value of B macroblocks that predict from one list or both.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <param name="kind">The kind of macroblock.</param>
    /// <param name="expected">The sample value the weighted prediction gives.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, H264TestSlice.BidirectionalList0, FirstOnlyValue)]
    [Arguments(true, H264TestSlice.BidirectionalList1, SecondOnlyValue)]
    [Arguments(true, H264TestSlice.BidirectionalBoth, BothValue)]
    [Arguments(false, H264TestSlice.BidirectionalList0, FirstOnlyValue)]
    [Arguments(false, H264TestSlice.BidirectionalList1, SecondOnlyValue)]
    [Arguments(false, H264TestSlice.BidirectionalBoth, BothValue)]
    public async Task BidirectionalFrame_WithExplicitWeights_AppliesThem(bool interlaced, int kind, int expected)
    {
        var sequenceParameterSet = SequenceParameterSetFor(interlaced);
        var pictureParameterSet = new H264TestPictureParameterSet { WeightedBidirectionalPredictionIndicator = 1 };
        var count = sequenceParameterSet.FrameMacroblocks;
        var first = new H264TestWeight(FirstWeight, FirstOffset, FirstWeight, FirstOffset, true, true);
        var second = new H264TestWeight(SecondWeight, SecondOffset, SecondWeight, SecondOffset, true, true);
        var table = new H264TestWeightTable(WeightDenominator, WeightDenominator, [first], [second]);
        var intra = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(EarlierValue, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var predicted = new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = LaterOrder, Macroblocks = FlatSeeds(LaterValue, count) }.Build(sequenceParameterSet, pictureParameterSet);
        var bidirectional = new H264TestSlice
        {
            Type = H264TestSlice.BidirectionalType,
            FrameNumber = AfterTwoFrames,
            ReferenceIndicator = 0,
            OrderLeastSignificantBits = BetweenOrder,
            Weights = table,
            Macroblocks = [.. Enumerable.Repeat(kind, count)],
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, intra, predicted, bidirectional);

        await Assert.That(frames).Count().IsEqualTo(AfterTwoFrames + 1);
        await Assert.That(FlatImage(sequenceParameterSet, expected).Matches(frames[1])).IsTrue();
    }

    /// <summary>Makes the seeds of the macroblocks of a picture whose samples all have one value.</summary>
    /// <param name="value">The sample value.</param>
    /// <param name="count">The number of macroblocks.</param>
    /// <returns>The seeds.</returns>
    private static int[] FlatSeeds(int value, int count) => [.. Enumerable.Repeat(H264TestSlice.FlatBase + value, count)];

    /// <summary>Makes the picture whose samples all have one value.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="value">The sample value.</param>
    /// <returns>The picture.</returns>
    private static H264TestImage FlatImage(H264TestSequenceParameterSet sequenceParameterSet, int value)
    {
        var image = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < sequenceParameterSet.FrameMacroblocks; index++)
        {
            image.PutFrameMacroblock(H264TestSlice.FlatBase + value, index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks);
        }

        return image;
    }
}
