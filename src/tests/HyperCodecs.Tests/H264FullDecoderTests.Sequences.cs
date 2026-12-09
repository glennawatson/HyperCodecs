// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks sequences that change size, field pairs that reset the memory and field pairs that are damaged.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The number of macroblocks across the wider picture of a stream that changes size.</summary>
    private const int WiderMacroblocks = 3;

    /// <summary>Checks that a new sequence of another size outputs the pictures of the old one and then decodes at the new size.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; otherwise the fast engine decodes it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task NewSequence_OfAnotherSize_DecodesAtTheNewSize(bool interlaced)
    {
        var first = SequenceParameterSetFor(interlaced);
        var second = SequenceParameterSetFor(interlaced);
        second.WidthMacroblocks = WiderMacroblocks;
        var pictureParameterSet = new H264TestPictureParameterSet();
        var before = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = Seeds(FirstSeed, first.FrameMacroblocks) }.Build(first, pictureParameterSet);
        var after = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = Seeds(SecondSeed, second.FrameMacroblocks) }.Build(second, pictureParameterSet);
        using var decoder = H264TestDecoder.Create(first, pictureParameterSet);
        List<VideoFrame> frames = [];
        decoder.Decode(H264TestDecoder.MakePacket(before, 0), frames);
        decoder.Decode(H264TestDecoder.MakePacket([second.Build(), pictureParameterSet.Build(), .. after], 1), frames);
        decoder.Flush(frames);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(frames[0].Width).IsEqualTo(first.Width);
        await Assert.That(ImageOf(second, SecondSeed).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that a packet that holds the slices of two pictures gives both pictures.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Packet_WithTwoPictures_GivesBoth()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        byte[][] both = [.. IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA), .. IntraFrame(sequenceParameterSet, pictureParameterSet, 1, MiddleOrder, SeedB)];
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, both);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(ImageOf(sequenceParameterSet, SeedB).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that two partitioned slices one after the other in a packet are both read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DataPartitioning_WithTwoSlicesInARow_ReadsBoth()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var half = sequenceParameterSet.FrameMacroblocks / TwoFrames;
        var first = new H264TestSlice
        { FrameNumber = 1, OrderLeastSignificantBits = MiddleOrder, Partitioned = true, Macroblocks = Seeds(FirstSeed, half) }.Build(sequenceParameterSet, pictureParameterSet);
        var second = new H264TestSlice
        {
            FrameNumber = 1,
            OrderLeastSignificantBits = MiddleOrder,
            Partitioned = true,
            FirstMacroblock = half,
            SliceIdentifier = 1,
            Macroblocks = Seeds(FirstSeed + half, half),
        }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA), [.. first, .. second]);

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(ImageOf(sequenceParameterSet, FirstSeed).Matches(frames[1])).IsTrue();
    }

    /// <summary>Checks that the memory reset operation in each field of a pair makes the pair the start of a new sequence.</summary>
    /// <param name="resetBottom">Whether the second field of the pair holds the operation; otherwise the first does.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FieldPair_WithTheMemoryReset_StartsANewSequence(bool resetBottom)
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var reset = new[] { H264TestCommand.ClearAll() };
        var top = new H264TestSlice { FrameNumber = 1, FieldPicture = true, OrderLeastSignificantBits = LateOrder, Marking = resetBottom ? [] : reset, Macroblocks = Seeds(SeedB, FieldMacroblocks) };
        var bottom = new H264TestSlice
        {
            FrameNumber = resetBottom ? 1 : 0,
            FieldPicture = true,
            BottomField = true,
            OrderLeastSignificantBits = LateOrder + 1,
            Marking = resetBottom ? reset : [],
            Macroblocks = Seeds(SeedB + PictureStep, FieldMacroblocks),
        };
        var frames = H264TestDecoder.Decode(
            sequenceParameterSet,
            pictureParameterSet,
            IntraFrame(sequenceParameterSet, pictureParameterSet, 0, 0, SeedA),
            top.Build(sequenceParameterSet, pictureParameterSet),
            bottom.Build(sequenceParameterSet, pictureParameterSet));

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < FieldMacroblocks; index++)
        {
            expected.PutFieldMacroblock(SeedB + index, index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks, false);
            expected.PutFieldMacroblock(SeedB + PictureStep + index, index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks, true);
        }

        await Assert.That(frames).Count().IsEqualTo(TwoFrames);
        await Assert.That(expected.Matches(frames[1])).IsTrue();
    }
}
