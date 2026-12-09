// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks that the loop filter walks the edges of fields and of macroblock pairs of every layout.
/// I_PCM macroblocks have a quantiser of 0, so intra pictures keep their samples whatever the filter does.
/// </summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The number of macroblock pairs across and down the pictures of the filter tests.</summary>
    private const int FilterSide = 3;

    /// <summary>Checks that every mix of frame and field pairs next to each other keeps its samples when the filter is on.</summary>
    /// <param name="layout">One letter for each pair in raster order: F for a frame pair and D for a field pair.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FDFDFDFDF")]
    [Arguments("DFDFDFDFD")]
    [Arguments("DDDFFFDDF")]
    [Arguments("FFFDDDFFD")]
    [Arguments("DFFDDFFDD")]
    public async Task MacroblockPairs_WithTheFilterOn_KeepTheirSamples(string layout)
    {
        var sequenceParameterSet = FilterSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks);
        var fieldPairs = layout.Select(static letter => letter == 'D').ToArray();
        var slice = new H264TestSlice { IsInstantaneousDecodingRefresh = true, DisableDeblocking = 0, Macroblocks = seeds, FieldPairs = fieldPairs }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, slice);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutPairs(expected, sequenceParameterSet, seeds, fieldPairs);
        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(expected.Matches(frames[0])).IsTrue();
    }

    /// <summary>Checks that predicted pictures with pairs of every layout next to each other are filtered and decode.</summary>
    /// <param name="layout">One letter for each pair in raster order: F for a frame pair and D for a field pair.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FDFDFDFDF")]
    [Arguments("DDDFFFDDF")]
    [Arguments("DFFDDFFDD")]
    public async Task MacroblockPairs_PredictedWithTheFilterOn_Decode(string layout)
    {
        var sequenceParameterSet = FilterSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var fieldPairs = layout.Select(static letter => letter == 'D').ToArray();
        var first = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, DisableDeblocking = 0, Macroblocks = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks), FieldPairs = fieldPairs }
            .Build(sequenceParameterSet, pictureParameterSet);
        var second = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = 1,
            OrderLeastSignificantBits = SecondOrder,
            DisableDeblocking = 0,
            Macroblocks = Seeds(SecondSeed, sequenceParameterSet.FrameMacroblocks),
            FieldPairs = fieldPairs,
        }.Build(sequenceParameterSet, pictureParameterSet);
        var third = new H264TestSlice
        {
            Type = H264TestSlice.PredictedType,
            FrameNumber = ThirdFrame,
            OrderLeastSignificantBits = LateOrder,
            DisableDeblocking = 0,
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
            FieldPairs = fieldPairs,
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, first, second, third);

        await Assert.That(frames).Count().IsEqualTo(ThreeFrames);
    }

    /// <summary>Checks that pictures coded as fields keep their samples when the filter is on.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FieldPictures_WithTheFilterOn_KeepTheirSamples()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var topSeeds = Seeds(FirstSeed, FieldMacroblocks);
        var bottomSeeds = Seeds(SecondSeed, FieldMacroblocks);
        var top = new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, DisableDeblocking = 0, Macroblocks = topSeeds }.Build(sequenceParameterSet, pictureParameterSet);
        var bottom = new H264TestSlice
        { FieldPicture = true, BottomField = true, OrderLeastSignificantBits = 1, DisableDeblocking = 0, Macroblocks = bottomSeeds }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, top, bottom);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutField(expected, sequenceParameterSet, topSeeds, false);
        PutField(expected, sequenceParameterSet, bottomSeeds, true);
        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(expected.Matches(frames[0])).IsTrue();
    }

    /// <summary>Makes the sequence parameter set of the filter tests: macroblock pairs, three pairs across and three down.</summary>
    /// <returns>The settings.</returns>
    private static H264TestSequenceParameterSet FilterSequenceParameterSet() => new()
    { FrameMacroblocksOnly = false, MacroblockAdaptiveFrameField = true, WidthMacroblocks = FilterSide, HeightMapUnits = FilterSide };
}
