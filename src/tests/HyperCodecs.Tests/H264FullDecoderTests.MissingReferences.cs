// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks B pictures whose references are missing or have a different size, as a stream that starts in the middle or changes size without an IDR picture has them.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The width, in macroblocks, of the picture a stream changes to.</summary>
    private const int ChangedWidth = 3;

    /// <summary>Checks that a B picture with nothing to refer to is refused.</summary>
    /// <param name="spatial">Whether the direct prediction is spatial rather than temporal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BidirectionalFrame_WithNoReferences_IsRefused(bool spatial)
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var bidirectional = SkippedBidirectional(sequenceParameterSet, pictureParameterSet, 0, BetweenOrder, 0, spatial);

        await Assert.That(() => H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, bidirectional)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a B picture whose references are wider than the picture it belongs to is refused or decoded without reading their motion.</summary>
    /// <param name="spatial">Whether the direct prediction is spatial rather than temporal.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BidirectionalFrame_WithReferencesOfAnotherWidth_DoesNotReadTheirMotion(bool spatial)
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var wider = ExtendedSequenceParameterSet();
        wider.WidthMacroblocks = ChangedWidth;
        var intra = new H264TestSlice { IsInstantaneousDecodingRefresh = true, Macroblocks = Seeds(SeedA, sequenceParameterSet.FrameMacroblocks) }.Build(sequenceParameterSet, pictureParameterSet);
        var predicted = SkippedFrame(sequenceParameterSet, pictureParameterSet, 1, LaterOrder);
        var bidirectional = SkippedBidirectional(wider, pictureParameterSet, AfterTwoFrames, BetweenOrder, 0, spatial);
        using var decoder = H264TestDecoder.Create(sequenceParameterSet, pictureParameterSet);
        var output = new List<VideoFrame>();
        decoder.Decode(H264TestDecoder.MakePacket(intra, 0), output);
        decoder.Decode(H264TestDecoder.MakePacket(predicted, 1), output);
        var changed = H264TestDecoder.MakePacket([wider.Build(), .. bidirectional], AfterTwoFrames);

        await Assert.That(() => decoder.Decode(changed, output)).Throws<InvalidDataException>();
    }
}
