// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks the decoder of fields and macroblock pairs.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The macroblocks of a frame of the default size when it is coded as fields.</summary>
    private const int FrameMacroblocks = 8;

    /// <summary>The seed of the second picture of a test.</summary>
    private const int SecondSeed = 50;

    /// <summary>The picture order count least significant bits of the second picture of a test.</summary>
    private const int SecondOrder = 4;

    /// <summary>Checks that a second field that is all skipped copies the first field of its frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FieldPair_SecondFieldSkipped_CopiesTheFirstField()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FieldMacroblocks);
        var top = new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var skipped = SkippedSeeds(FieldMacroblocks);
        var bottom = new H264TestSlice
        { Type = H264TestSlice.PredictedType, FieldPicture = true, BottomField = true, OrderLeastSignificantBits = 1, Macroblocks = skipped }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, top, bottom);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutField(expected, sequenceParameterSet, seeds, false);
        PutField(expected, sequenceParameterSet, seeds, true);
        await Assert.That(frames).Count().IsEqualTo(1);

        // Chroma of a field that refers to the other parity is shifted by a quarter sample, so only the luma is a plain copy.
        await Assert.That(expected.MatchesLuma(frames[0])).IsTrue();
    }

    /// <summary>Checks that a first field with no second field is output with the missing lines copied from the field that is there.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnpairedField_IsOutputWithTheMissingLinesCopied()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FieldMacroblocks);
        var field = new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, Macroblocks = seeds }.Build(sequenceParameterSet, pictureParameterSet);
        var frameSeeds = Seeds(SecondSeed, FrameMacroblocks);
        var frame = new H264TestSlice
        { IsInstantaneousDecodingRefresh = true, InstantaneousDecodingRefreshPictureIdentifier = 1, Macroblocks = frameSeeds }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, field, frame);

        var first = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutField(first, sequenceParameterSet, seeds, false);
        PutField(first, sequenceParameterSet, seeds, true);
        var second = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < FrameMacroblocks; index++)
        {
            second.PutFrameMacroblock(frameSeeds[index], index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks);
        }

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(first.Matches(frames[0])).IsTrue();
        await Assert.That(second.Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that a frame of macroblock pairs keeps each pair's own frame or field layout.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MacroblockPairs_Intra_KeepTheFrameOrFieldLayoutOfEachPair()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        sequenceParameterSet.MacroblockAdaptiveFrameField = true;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FrameMacroblocks);
        bool[] fieldPairs = [true, false, false, true];
        var slice = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = seeds, FieldPairs = fieldPairs }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, slice);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutPairs(expected, sequenceParameterSet, seeds, fieldPairs);
        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(expected.Matches(frames[0])).IsTrue();
    }

    /// <summary>Checks that skipped macroblock pairs copy the pairs of the reference frame, whatever their layout.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MacroblockPairs_Skipped_CopyTheReferenceFrame()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        sequenceParameterSet.MacroblockAdaptiveFrameField = true;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FrameMacroblocks);
        bool[] fieldPairs = [true, false, false, true];
        var first = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = seeds, FieldPairs = fieldPairs }.Build(sequenceParameterSet, pictureParameterSet);
        var skipped = SkippedSeeds(FrameMacroblocks);
        var second = new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = SecondOrder, Macroblocks = skipped, FieldPairs = fieldPairs }
            .Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, first, second);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutPairs(expected, sequenceParameterSet, seeds, fieldPairs);
        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(expected.Matches(frames[0])).IsTrue();
        await Assert.That(expected.Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that a bottom macroblock that is not skipped after a skipped top macroblock reads its own field flag.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MacroblockPairs_TopSkippedBottomCoded_ReadsTheFieldFlagForTheBottom()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        sequenceParameterSet.MacroblockAdaptiveFrameField = true;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var seeds = Seeds(FirstSeed, FrameMacroblocks);
        bool[] fieldPairs = [false, false, false, false];
        var first = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = seeds, FieldPairs = fieldPairs }.Build(sequenceParameterSet, pictureParameterSet);
        int[] mixed = [H264TestSlice.Skipped, SecondSeed, H264TestSlice.Skipped, H264TestSlice.Skipped, H264TestSlice.Skipped, H264TestSlice.Skipped, H264TestSlice.Skipped, H264TestSlice.Skipped];
        var second = new H264TestSlice
        { Type = H264TestSlice.PredictedType, FrameNumber = 1, OrderLeastSignificantBits = SecondOrder, Macroblocks = mixed, FieldPairs = fieldPairs }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, first, second);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        PutPairs(expected, sequenceParameterSet, seeds, fieldPairs);
        expected.PutFrameMacroblock(SecondSeed, 0, 1);
        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(expected.Matches(frames[1])).IsTrue();
    }

    /// <summary>Puts the macroblocks of one field into an expected picture.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="seeds">The seeds of the macroblocks in raster order.</param>
    /// <param name="bottom">Whether the field is the bottom field.</param>
    private static void PutField(H264TestImage image, H264TestSequenceParameterSet sequenceParameterSet, int[] seeds, bool bottom)
    {
        for (var index = 0; index < seeds.Length; index++)
        {
            image.PutFieldMacroblock(seeds[index], index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks, bottom);
        }
    }

    /// <summary>Puts the macroblocks of a frame of macroblock pairs into an expected picture.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="seeds">The seeds of the macroblocks in decoding order.</param>
    /// <param name="fieldPairs">Which pairs are field pairs.</param>
    private static void PutPairs(H264TestImage image, H264TestSequenceParameterSet sequenceParameterSet, int[] seeds, bool[] fieldPairs)
    {
        for (var pair = 0; pair < fieldPairs.Length; pair++)
        {
            var column = pair % sequenceParameterSet.WidthMacroblocks;
            var pairRow = pair / sequenceParameterSet.WidthMacroblocks;
            if (fieldPairs[pair])
            {
                image.PutPairFieldMacroblock(seeds[pair * PairSize], column, pairRow, false);
                image.PutPairFieldMacroblock(seeds[(pair * PairSize) + 1], column, pairRow, true);
                continue;
            }

            image.PutFrameMacroblock(seeds[pair * PairSize], column, pairRow * PairSize);
            image.PutFrameMacroblock(seeds[(pair * PairSize) + 1], column, (pairRow * PairSize) + 1);
        }
    }
}
