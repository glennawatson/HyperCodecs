// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks the decoder of interlaced and other less common H.264 streams against pictures whose samples are known from the I_PCM macroblocks that were written.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The macroblocks of a field of the default size.</summary>
    private const int FieldMacroblocks = 4;

    /// <summary>The seed of the first macroblock of a picture.</summary>
    private const int FirstSeed = 10;

    /// <summary>The seed step between pictures.</summary>
    private const int PictureStep = 20;

    /// <summary>Checks that a frame coded as two I fields decodes to the lines of both.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FieldPair_Intra_InterleavesTheFieldLines()
    {
        var sequenceParameterSet = InterlacedSequenceParameterSet();
        var pictureParameterSet = new H264TestPictureParameterSet();
        var topSeeds = Seeds(FirstSeed, FieldMacroblocks);
        var bottomSeeds = Seeds(FirstSeed + PictureStep, FieldMacroblocks);
        var top = new H264TestSlice { IsInstantaneousDecodingRefresh = true, FieldPicture = true, Macroblocks = topSeeds }.Build(sequenceParameterSet, pictureParameterSet);
        var bottom = new H264TestSlice { FieldPicture = true, BottomField = true, OrderLeastSignificantBits = 1, Macroblocks = bottomSeeds }.Build(sequenceParameterSet, pictureParameterSet);
        var frames = H264TestDecoder.Decode(sequenceParameterSet, pictureParameterSet, top, bottom);

        var expected = new H264TestImage(sequenceParameterSet.Width, sequenceParameterSet.Height);
        for (var index = 0; index < FieldMacroblocks; index++)
        {
            expected.PutFieldMacroblock(topSeeds[index], index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks, false);
            expected.PutFieldMacroblock(bottomSeeds[index], index % sequenceParameterSet.WidthMacroblocks, index / sequenceParameterSet.WidthMacroblocks, true);
        }

        await Assert.That(frames).Count().IsEqualTo(1);
        await Assert.That(expected.Matches(frames[0])).IsTrue();
    }

    /// <summary>Gets the sequence parameter set of interlaced video.</summary>
    /// <returns>The settings.</returns>
    internal static H264TestSequenceParameterSet InterlacedSequenceParameterSet() => new() { FrameMacroblocksOnly = false };

    /// <summary>Gets the sequence parameter set of the engine a test runs against.</summary>
    /// <param name="interlaced">Whether the stream is interlaced, which the full engine decodes; the progressive stream goes to the fast engine.</param>
    /// <returns>The settings.</returns>
    internal static H264TestSequenceParameterSet SequenceParameterSetFor(bool interlaced) => interlaced ? InterlacedSequenceParameterSet() : new();

    /// <summary>Makes the seeds of the macroblocks of a picture.</summary>
    /// <param name="first">The seed of the first macroblock.</param>
    /// <param name="count">The number of macroblocks.</param>
    /// <returns>The seeds.</returns>
    internal static int[] Seeds(int first, int count) => [.. Enumerable.Range(first, count)];

    /// <summary>Makes a slice's macroblocks that are all skipped.</summary>
    /// <param name="count">The number of macroblocks.</param>
    /// <returns>The macroblocks.</returns>
    internal static int[] SkippedSeeds(int count) => [.. Enumerable.Repeat(H264TestSlice.Skipped, count)];
}
