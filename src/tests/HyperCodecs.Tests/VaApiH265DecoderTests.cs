// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks the hardware H.265 decoder: which streams it takes and how it hands pictures back.</summary>
public sealed class VaApiH265DecoderTests
{
    /// <summary>The H.265 fixtures the hardware path does not take, because they use scaling lists.</summary>
    private static readonly string[] UnsupportedFiles = ["h265-intra-scaling-list.mp4", "h265-scaling-list.mp4"];

    /// <summary>Gets the unsupported fixtures as test cases.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<string>> Unsupported() => UnsupportedFiles.Select(static name => (Func<string>)(() => name));

    /// <summary>A track whose configuration holds no sequence parameter set gives the reason and no decoder.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_NoSequenceParameterSet_GivesTheReason()
    {
        using var folder = new VaTestFolder();
        var track = VaTestStreams.VideoTrack(VaTestStreams.H265File) with { Configuration = default };

        var decoder = VaApiH265Decoder.TryCreate(track, folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The H.265 configuration has no sequence parameter set");
    }

    /// <summary>A stream the hardware path does not take gives the reason and no decoder.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task.</returns>
    [Test]
    [MethodDataSource(nameof(Unsupported))]
    public async Task TryCreate_UnsupportedStream_GivesTheReason(string file)
    {
        using var folder = new VaTestFolder();

        var decoder = VaApiH265Decoder.TryCreate(VaTestStreams.VideoTrack(file), folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The stream is not 8 bit 4:2:0 without scaling lists");
    }

    /// <summary>A folder without render nodes gives the no render node failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_FolderWithoutRenderNodes_GivesNoRenderNodeFailure()
    {
        using var folder = new VaTestFolder();

        var decoder = VaApiH265Decoder.TryCreate(VaTestStreams.VideoTrack(VaTestStreams.H265File), folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo("There is no DRM render node");
    }

    /// <summary>A frame that is given back is reused for a later picture, and the pictures stay the same.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Recycle_FrameGivenBack_IsReusedForTheNextRun()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }

        var track = VaTestStreams.VideoTrack(VaTestStreams.H265File);
        using var decoder = VaApiH265Decoder.TryCreate(track, out var failure);
        if (decoder is null)
        {
            Skip.Test($"This machine has no hardware H.265 decoder: {failure}");
        }

        var first = VaTestStreams.DecodeAll(VaTestStreams.H265File, Required.Value(decoder));
        var expected = first.Select(static frame => frame.Y.ToArray()).ToList();
        foreach (var frame in first)
        {
            decoder.Recycle(frame);
        }

        decoder.Reset();
        var second = VaTestStreams.DecodeAll(VaTestStreams.H265File, decoder);

        await Assert.That(second.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < expected.Count; index++)
        {
            await Assert.That(second[index].Y).IsEquivalentTo(expected[index]);
        }
    }
}
