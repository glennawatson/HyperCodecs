// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks switching slices and data partitioning of the Extended profile.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The flat value of the reference picture of the switching tests.</summary>
    private const int FlatReference = 200;

    /// <summary>The luma value a flat 200 picture takes when it passes through the transform and quantiser of a switching slice at quantiser 26.</summary>
    private const int SwitchedLuma = 202;

    /// <summary>The luma value that the neutral prediction of a switching intra macroblock takes at quantiser 26.</summary>
    private const int SwitchedIntraLuma = 127;

    /// <summary>The value of a sample of the middle of the range.</summary>
    private const int Neutral = 128;

    /// <summary>How far the slice quantiser moves from the picture quantiser in the test of an intra macroblock in an SP slice.</summary>
    private const int QuantiserShift = 5;

    /// <summary>The NAL units of a slice written as three partitions.</summary>
    private const int ThreePartitions = 3;

    /// <summary>The luma samples along a macroblock.</summary>
    private const int MacroblockSamples = 16;

    /// <summary>The flat seed of the reference picture.</summary>
    private const int FlatSeed = H264TestSlice.FlatBase + FlatReference;

    /// <summary>Checks that skipped macroblocks of an SP slice are requantised.</summary>
    /// <param name="forSwitch">The sp_for_switch_flag.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SwitchingPredicted_SkippedMacroblocks_AreRequantised(bool forSwitch)
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reference = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(sequenceParameterSet) }.Build(sequenceParameterSet, pictureParameterSet);
        var predicted = new H264TestSlice
        {
            Type = H264TestSlice.SwitchingPredictedType,
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            SwitchingPredictedForSwitch = forSwitch,
            Macroblocks = SkippedSeeds(sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, predicted);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(frames[1].Y.AsSpan().ToArray().All(static sample => sample == SwitchedLuma)).IsTrue();
        await Assert.That(frames[1].U.AsSpan().ToArray().All(static sample => sample == FlatReference)).IsTrue();
    }

    /// <summary>Checks that an intra macroblock of an SP slice is not requantised and that a different quantiser still decodes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SwitchingPredicted_IntraMacroblock_KeepsItsSamples()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reference = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(sequenceParameterSet) }.Build(sequenceParameterSet, pictureParameterSet);
        int[] mixed = [H264TestSlice.Skipped, SecondSeed, H264TestSlice.Skipped, H264TestSlice.Skipped];
        var predicted = new H264TestSlice
        {
            Type = H264TestSlice.SwitchingPredictedType,
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            QuantiserDelta = QuantiserShift,
            SwitchingQuantiserDelta = -QuantiserShift,
            Macroblocks = mixed,
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, predicted);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        expected.PutFrameMacroblock(SecondSeed, 1, 0);
        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(frames[1].Y.AsSpan().Slice(MacroblockSamples, MacroblockSamples).SequenceEqual(expected.Luma.AsSpan(MacroblockSamples, MacroblockSamples))).IsTrue();
    }

    /// <summary>Checks that an SI slice predicts its macroblocks from their neighbours and requantises them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SwitchingIntra_Macroblocks_AreRequantisedPredictions()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reference = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(sequenceParameterSet) }.Build(sequenceParameterSet, pictureParameterSet);
        var switching = new H264TestSlice
        {
            Type = H264TestSlice.SwitchingIntraType,
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            Macroblocks = [.. Enumerable.Repeat(H264TestSlice.SwitchingIntra, sequenceParameterSet.FrameMacroblocks)],
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, switching);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(frames[1].Y.AsSpan().ToArray().All(static sample => sample == SwitchedIntraLuma)).IsTrue();
        await Assert.That(frames[1].U.AsSpan().ToArray().All(static sample => sample == Neutral)).IsTrue();
    }

    /// <summary>Checks that an SI slice can also hold I_PCM macroblocks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SwitchingIntra_PulseCodeModulationMacroblock_KeepsItsSamples()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks);
        var switching = new H264TestSlice { Type = H264TestSlice.SwitchingIntraType, IsInstantaneousDecodingRefresh = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, switching);

        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(ImageOf(sequenceParameterSet, FirstSeed).Matches(frames[0])).IsTrue();
    }

    /// <summary>Checks that a slice split into three partitions decodes like the same slice in one piece.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DataPartitioning_WithEveryPartition_DecodesTheSlice()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reference = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(sequenceParameterSet) }.Build(sequenceParameterSet, pictureParameterSet);
        var slice = new H264TestSlice
        {
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            Partitioned = true,
            SliceIdentifier = 0,
            Macroblocks = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, slice);

        await Assert.That(slice).Count().IsEqualTo(TwoFrames);
        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(ImageOf(sequenceParameterSet, FirstSeed).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that macroblocks whose partition is missing are concealed with neutral samples.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DataPartitioning_WithoutPartitionB_ConcealsTheMacroblocks()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reference = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(sequenceParameterSet) }.Build(sequenceParameterSet, pictureParameterSet);
        var slice = new H264TestSlice
        {
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            Partitioned = true,
            DropPartitionB = true,
            Macroblocks = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, slice);

        await Assert.That(slice).Count().IsEqualTo(1);
        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(frames[1].Y.AsSpan().ToArray().All(static sample => sample == Neutral)).IsTrue();
        await Assert.That(frames[1].V.AsSpan().ToArray().All(static sample => sample == Neutral)).IsTrue();
    }

    /// <summary>Checks that an empty partition C is accepted and that partitions of another slice are ignored.</summary>
    /// <param name="otherSlice">Whether partitions B and C belong to another slice, which leaves the macroblocks concealed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DataPartitioning_WithPartitionC_UsesOnlyThePartitionsOfTheSlice(bool otherSlice)
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reference = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = FlatSeeds(sequenceParameterSet) }.Build(sequenceParameterSet, pictureParameterSet);
        var slice = new H264TestSlice
        {
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            Partitioned = true,
            AddPartitionC = true,
            OtherSliceIdentifierInPartitions = otherSlice,
            Macroblocks = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, slice);

        await Assert.That(slice).Count().IsEqualTo(ThreePartitions);
        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(otherSlice ? frames[1].Y.AsSpan().ToArray().All(static sample => sample == Neutral) : ImageOf(sequenceParameterSet, FirstSeed).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that partitions of a stream whose slices carry a redundant picture count are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DataPartitioning_WithRedundantPictureCounts_ReadsThePartitions()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet { RedundantPictureCountPresent = true };
        var reference = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, Macroblocks = Seeds(SecondSeed, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var slice = new H264TestSlice
        { FrameNumber = 1, OrderLeastSignificantBits = MiddleOrder, Partitioned = true, Macroblocks = Seeds(FirstSeed, sequenceParameterSet.FrameMacroblocks) }
            .Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, reference, slice);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(ImageOf(sequenceParameterSet, FirstSeed).Matches(frames[1])).IsTrue();
    }

    /// <summary>Makes the seeds of a picture of flat macroblocks.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The seeds.</returns>
    private static int[] FlatSeeds(H264TestSequenceParameterSet sequenceParameterSet) => [.. Enumerable.Repeat(FlatSeed, sequenceParameterSet.FrameMacroblocks)];
}
