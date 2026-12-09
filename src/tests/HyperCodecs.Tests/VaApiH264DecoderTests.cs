// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks the hardware H.264 decoder: which streams it takes, how it describes pictures to the driver, and how it treats damaged packets.</summary>
public sealed class VaApiH264DecoderTests
{
    /// <summary>The profile_idc of the baseline profile.</summary>
    private const int BaselineIndicator = 66;

    /// <summary>The profile_idc of the main profile.</summary>
    private const int MainIndicator = 77;

    /// <summary>The profile_idc of the high profile.</summary>
    private const int HighIndicator = 100;

    /// <summary>The VA-API profile for the constrained baseline profile.</summary>
    private const int ConstrainedBaselineProfile = 13;

    /// <summary>The VA-API profile for the main profile.</summary>
    private const int MainProfile = 6;

    /// <summary>The VA-API profile for the high profile.</summary>
    private const int HighProfile = 7;

    /// <summary>A bit depth the hardware path does not read.</summary>
    private const int TenBits = 10;

    /// <summary>The chroma format of 4:2:2 video.</summary>
    private const int Chroma422 = 2;

    /// <summary>The surface of the test pictures.</summary>
    private const uint Surface = 7;

    /// <summary>The frame number of the test short-term picture.</summary>
    private const int FrameNumber = 5;

    /// <summary>The long-term frame index of the test long-term picture.</summary>
    private const int LongTermIndex = 2;

    /// <summary>The picture order count of the test pictures.</summary>
    private const int OrderCount = 12;

    /// <summary>The first byte of a supplemental enhancement information unit (type 6).</summary>
    private const byte SupplementalHeader = 0x06;

    /// <summary>The last byte of a supplemental enhancement information unit that holds no message.</summary>
    private const byte SupplementalTrailer = 0x80;

    /// <summary>The reason the hardware path gives for a stream it does not take.</summary>
    private const string UnsupportedStep = "The stream is not 8 bit 4:2:0 progressive H.264";

    /// <summary>The bytes of a NAL unit length.</summary>
    private const int LengthBytes = 4;

    /// <summary>The H.264 fixtures the hardware path does not take.</summary>
    private static readonly string[] UnsupportedFiles =
    [
        "h264-10bit-420-cabac.mp4",
        "h264-422-cabac.mp4",
        "h264-444-cabac.mp4",
        "h264-420-lossless-cabac.mp4",
        "h264-field-cavlc.mp4",
        "h264-mbaff-cabac.mp4",
        "h264-gray-cabac.mp4",
    ];

    /// <summary>The H.264 fixtures with the baseline, main and high profiles.</summary>
    private static readonly string[] ProfileFiles = [VaTestStreams.H264File, "h264-p-cabac.mp4", "h264-high-intra-cabac.mp4"];

    /// <summary>Gets the unsupported fixtures as test cases.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<string>> Unsupported() => UnsupportedFiles.Select(static name => (Func<string>)(() => name));

    /// <summary>Gets the profile fixtures as test cases.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<string>> Profiles() => ProfileFiles.Select(static name => (Func<string>)(() => name));

    /// <summary>A stream the hardware path does not take gives the reason and no decoder.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task.</returns>
    [Test]
    [MethodDataSource(nameof(Unsupported))]
    public async Task TryCreate_UnsupportedStream_GivesTheReason(string file)
    {
        using var folder = new VaTestFolder();

        var decoder = VaApiH264Decoder.TryCreate(VaTestStreams.VideoTrack(file), folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>A track without a configuration gives the reason and no decoder.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_NoConfiguration_GivesTheReason()
    {
        using var folder = new VaTestFolder();
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File) with { Configuration = default };

        var decoder = VaApiH264Decoder.TryCreate(track, folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>A configuration without a sequence parameter set gives the reason and no decoder.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryCreate_NoSequenceParameterSet_GivesTheReason()
    {
        using var folder = new VaTestFolder();
        byte[] configuration = [1, 0, 0, 0, 0xFF, 0xE0, 0];
        var track = VaTestStreams.VideoTrack(VaTestStreams.H264File) with { Configuration = configuration };

        var decoder = VaApiH264Decoder.TryCreate(track, folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo(UnsupportedStep);
    }

    /// <summary>A folder without render nodes gives the no render node failure for every profile.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task.</returns>
    [Test]
    [MethodDataSource(nameof(Profiles))]
    public async Task TryCreate_FolderWithoutRenderNodes_GivesNoRenderNodeFailure(string file)
    {
        using var folder = new VaTestFolder();

        var decoder = VaApiH264Decoder.TryCreate(VaTestStreams.VideoTrack(file), folder.Path, out var failure);

        await Assert.That(decoder).IsNull();
        await Assert.That(failure.Step).IsEqualTo("There is no DRM render node");
    }

    /// <summary>Each unsupported feature on its own makes a stream unsupported, and a plain stream is supported.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task IsSupported_EachUnsupportedFeature_RefusesTheStream()
    {
        var sps = Required.Value(H264Decoder.ReadSets(VaTestStreams.VideoTrack(VaTestStreams.H264File), out _)?.FirstSequenceParameterSet());

        await Assert.That(VaApiH264Decoder.IsSupported(sps)).IsTrue();
        await Assert.That(VaApiH264Decoder.IsSupported(sps with { FrameMacroblocksOnly = false })).IsFalse();
        await Assert.That(VaApiH264Decoder.IsSupported(sps with { ChromaFormat = Chroma422 })).IsFalse();
        await Assert.That(VaApiH264Decoder.IsSupported(sps with { BitDepthLuma = TenBits })).IsFalse();
        await Assert.That(VaApiH264Decoder.IsSupported(sps with { BitDepthChroma = TenBits })).IsFalse();
        await Assert.That(VaApiH264Decoder.IsSupported(sps with { SeparateColourPlanes = true })).IsFalse();
        await Assert.That(VaApiH264Decoder.IsSupported(sps with { TransformBypass = true })).IsFalse();
    }

    /// <summary>The profiles to try follow the stream's profile and always end with the high profile.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task CandidateProfiles_EachProfileIndicator_EndsWithTheHighProfile()
    {
        await Assert.That(VaApiH264Decoder.CandidateProfiles(BaselineIndicator).ToArray()).IsEquivalentTo([ConstrainedBaselineProfile, HighProfile]);
        await Assert.That(VaApiH264Decoder.CandidateProfiles(MainIndicator).ToArray()).IsEquivalentTo([MainProfile, HighProfile]);
        await Assert.That(VaApiH264Decoder.CandidateProfiles(HighIndicator).ToArray()).IsEquivalentTo([HighProfile]);
    }

    /// <summary>A short-term frame is described by its frame number and a long-term frame by its long-term index.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Reference_ShortAndLongTermFrames_AreDescribedForTheDriver()
    {
        var picture = new H264Picture(0, 0) { Surface = Surface, PictureOrderCount = OrderCount };
        H264ReferencePicture shortTerm = new(picture, FrameNumber);
        H264ReferencePicture longTerm = new(picture, FrameNumber) { IsLongTerm = true, LongTermFrameIndex = LongTermIndex };

        await Assert.That(VaApiH264Decoder.Reference(shortTerm)).IsEqualTo(new(Surface, FrameNumber, PictureEntry.ShortTerm, OrderCount, OrderCount));
        await Assert.That(VaApiH264Decoder.Reference(longTerm)).IsEqualTo(new(Surface, LongTermIndex, PictureEntry.LongTerm, OrderCount, OrderCount));
    }

    /// <summary>A packet whose unit length runs past its end throws InvalidDataException.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_UnitLengthPastTheEnd_ThrowsInvalidDataException()
    {
        using var decoder = OpenOrSkip();
        var packet = new MediaPacket();
        byte[] damaged = [0, 0, 0xFF, 0xFF, 0x65, 0x88];
        damaged.CopyTo(packet.Begin(0, damaged.Length, 0, 0, isKey: true));
        var frames = new List<VideoFrame>();

        await Assert.That(() => decoder.Decode(packet, frames)).Throws<InvalidDataException>();
        await Assert.That(frames.Count).IsEqualTo(0);
    }

    /// <summary>A packet of parameter sets and other units makes no picture and leaves the decoder working.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Decode_ParameterSetsAndOtherUnits_MakeNoPicture()
    {
        using var decoder = OpenOrSkip();
        var bytes = VaTestStreams.ParameterSetPacket(VaTestStreams.VideoTrack(VaTestStreams.H264File), [SupplementalHeader, SupplementalTrailer]);
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, isKey: true));
        var frames = new List<VideoFrame>();

        decoder.Decode(packet, frames);
        decoder.Flush(frames);

        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(bytes.Length).IsGreaterThan(LengthBytes);
    }

    /// <summary>Opens a decoder on the default render node, or skips the test when the machine has none that decodes the stream.</summary>
    /// <returns>The decoder.</returns>
    private static VaApiH264Decoder OpenOrSkip()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }

        var decoder = VaApiH264Decoder.TryCreate(VaTestStreams.VideoTrack(VaTestStreams.H264File), out var failure);
        if (decoder is null)
        {
            Skip.Test($"This machine has no hardware H.264 decoder: {failure}");
        }

        return Required.Value(decoder);
    }
}
