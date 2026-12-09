// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks how the Linux decoder factory chooses between the graphics hardware and the C# decoders.</summary>
public sealed class LinuxVideoDecodersTests
{
    /// <summary>The width that makes a picture large enough for the hardware to pay for itself.</summary>
    private const int LargeWidth = 1920;

    /// <summary>The height that makes a picture large enough for the hardware to pay for itself.</summary>
    private const int LargeHeight = 1080;

    /// <summary>The H.264 fixture whose coding the hardware path does not take.</summary>
    private const string UnsupportedFile = "h264-10bit-420-cabac.mp4";

    /// <summary>The sound track the tests use for a track no video decoder reads.</summary>
    private const int Channels = 2;

    /// <summary>The sample rate of the sound track.</summary>
    private const int SampleRate = 48_000;

    /// <summary>A null track throws ArgumentNullException from each entry point.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_NullTrack_Throws()
    {
        await Assert.That(static () => LinuxVideoDecoders.Create(TestArguments.Null<MediaTrack>())).Throws<ArgumentNullException>();
        await Assert.That(static () => LinuxVideoDecoders.TryCreate(TestArguments.Null<MediaTrack>(), out _)).Throws<ArgumentNullException>();
    }

    /// <summary>A large picture the hardware reads gets the hardware decoder.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(VaTestStreams.H264File)]
    [Arguments(VaTestStreams.H265File)]
    public async Task Create_LargeTrackThatTheHardwareReads_GivesAHardwareDecoder(string file)
    {
        SkipUnlessLinux();
        var track = Large(VaTestStreams.VideoTrack(file));
        using var hardware = LinuxVideoDecoders.TryCreate(track, out var reason);
        if (hardware is null)
        {
            Skip.Test($"This machine has no hardware decoder for {file}: {reason}");
        }

        using var decoder = LinuxVideoDecoders.Create(track);

        await Assert.That(decoder is VaApiH264Decoder or VaApiH265Decoder).IsTrue();
    }

    /// <summary>A large picture the hardware does not read gets the C# decoder.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_LargeTrackThatTheHardwareRefuses_GivesTheManagedDecoder()
    {
        SkipUnlessLinux();
        var track = Large(VaTestStreams.VideoTrack(UnsupportedFile));

        using var decoder = LinuxVideoDecoders.Create(track);

        await Assert.That(decoder).IsNotNull();
        await Assert.That(decoder is VaApiH264Decoder or VaApiH265Decoder).IsFalse();
    }

    /// <summary>A small picture gets the C# decoder without the hardware being tried.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_SmallTrack_GivesTheManagedDecoder()
    {
        SkipUnlessLinux();

        using var decoder = LinuxVideoDecoders.Create(VaTestStreams.VideoTrack(VaTestStreams.H264File));

        await Assert.That(decoder).IsNotNull();
        await Assert.That(decoder is VaApiH264Decoder or VaApiH265Decoder).IsFalse();
    }

    /// <summary>A track no decoder reads gives no decoder, large or small.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_TrackNoDecoderReads_GivesNull()
    {
        SkipUnlessLinux();
        var small = new MediaTrack(0, MediaTrackKind.Audio, MediaCodec.Pcm, SampleRate, Channels, Channels, 0, 0, ReadOnlyMemory<byte>.Empty);

        await Assert.That(LinuxVideoDecoders.Create(small)).IsNull();
        await Assert.That(LinuxVideoDecoders.Create(Large(small))).IsNull();
    }

    /// <summary>A folder without render nodes gives the no render node reason for both codings.</summary>
    /// <param name="file">The fixture.</param>
    /// <returns>A task.</returns>
    [Test]
    [Arguments(VaTestStreams.H264File)]
    [Arguments(VaTestStreams.H265File)]
    public async Task TryCreate_FolderWithoutRenderNodes_GivesTheReason(string file)
    {
        using var folder = new VaTestFolder();

        var decoder = LinuxVideoDecoders.TryCreate(VaTestStreams.VideoTrack(file), folder.Path, out var reason);

        await Assert.That(decoder).IsNull();
        await Assert.That(reason).IsEqualTo("There is no DRM render node (0x00000000)");
    }

    /// <summary>Makes a copy of a track that claims to be a large picture.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The track with a large size.</returns>
    private static MediaTrack Large(MediaTrack track) => track with { Width = LargeWidth, Height = LargeHeight };

    /// <summary>Skips the test when the system is not Linux, where VA-API is not used.</summary>
    private static void SkipUnlessLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }
    }
}
