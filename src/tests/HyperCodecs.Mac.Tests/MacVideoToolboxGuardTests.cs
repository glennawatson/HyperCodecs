// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VideoToolbox;
using CoreNative = HyperCodecs.Platform.Video.VideoToolbox.NativeMethods;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks how the VideoToolbox decoder takes the failures a healthy system does not give.</summary>
public sealed partial class MacVideoToolboxGuardTests
{
    /// <summary>The H.264 fixture.</summary>
    private const string H264File = "av-h264-aac-text.mp4";

    /// <summary>The side of the small test picture.</summary>
    private const int Side = 16;

    /// <summary>The side of a picture far larger than the test buffer.</summary>
    private const int LargeSide = 1024;

    /// <summary>The four character code <c>BGRA</c>.</summary>
    private const uint Bgra = 0x42475241;

    /// <summary>The status VideoToolbox gives when it has no decoder (<c>kVTCouldNotFindVideoDecoderErr</c>).</summary>
    private const int NoDecoder = -12_906;

    /// <summary>A decoder whose session did not start is let go of, with the status in the reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Finish_FailedSession_GivesNoDecoder()
    {
        var started = VideoToolboxDecoder.TryCreate(Track(), out var startFailure);
        await Assert.That(started).IsNotNull().Because(startFailure.ToString());

        var kept = VideoToolboxDecoder.Finish(Required(started), NoDecoder, out var failure);

        await Assert.That(kept).IsNull();
        await Assert.That(failure.Result).IsEqualTo(NoDecoder);
        await Assert.That(failure.ReasonWhenMissing(kept)).IsNotNull();
    }

    /// <summary>A reason is given only when there is no decoder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReasonWhenMissing_WithADecoder_IsNull()
    {
        using var decoder = VideoDecoders.Create(Track());
        DecoderFailure failure = new("step", 1);

        await Assert.That(failure.ReasonWhenMissing(decoder)).IsNull();
    }

    /// <summary>A failed call throws, and a successful one does not.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Require_Status_ThrowsOnlyOnFailure()
    {
        await Assert.That(static () => VideoToolboxDecoder.Require(0, "work")).ThrowsNothing();
        await Assert.That(static () => VideoToolboxDecoder.Require(NoDecoder, "work")).Throws<InvalidDataException>();
    }

    /// <summary>A record with a sequence parameter set and no picture parameter set is refused by CoreMedia, with its status.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_NoPictureParameterSet_GivesTheStatus()
    {
        // An AVC record: version, profile, compatibility, level, 4 byte lengths, one 4 byte sequence set, no picture sets.
        byte[] record = [1, 66, 0, 30, 0xFF, 0xE1, 0, 4, 0x67, 66, 0, 30, 0];
        MediaTrack track = new(0, MediaTrackKind.Video, MediaCodec.H264, 0, 0, 0, Side, Side, record);

        using var description = FormatDescription.Create(track, out var failure);

        await Assert.That(description).IsNull();
        await Assert.That(failure.Result).IsNotEqualTo(0);
    }

    /// <summary>An empty packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_EmptyPacket_Throws()
    {
        using var decoder = PlatformVideoDecoders.TryCreate(Track(), out var reason);
        await Assert.That(decoder).IsNotNull().Because(reason ?? "macOS decodes H.264.");

        await Assert.That(() => decoder!.Decode(new(), [])).Throws<InvalidDataException>();
    }

    /// <summary>Pictures that cannot be locked, or are in a layout that is not read, give a reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryCopy_UnreadablePictures_GiveAReason()
    {
        await Assert.That(CopyNothing()).IsNotNull();
        await Assert.That(Copy(Bgra, Side)).IsNotNull();
        await Assert.That(Copy(PixelBufferRequest.VideoRangeNv12, LargeSide)).IsNotNull();
    }

    /// <summary>Both NV12 layouts are copied.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PixelBufferRequest.VideoRangeNv12)]
    [Arguments(PixelBufferRequest.FullRangeNv12)]
    public async Task TryCopy_Nv12_Copies(uint layout) => await Assert.That(Copy(layout, Side)).IsNull();

    /// <summary>Makes the H.264 track of the fixture.</summary>
    /// <returns>The track.</returns>
    /// <exception cref="InvalidDataException">The fixture does not open.</exception>
    private static MediaTrack Track()
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", H264File)) ?? throw new InvalidDataException("The fixture did not open.");
        return container.Tracks[container.FindTrack(MediaTrackKind.Video)];
    }

    /// <summary>Takes a decoder that must exist.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <returns>It, known not to be null.</returns>
    /// <exception cref="InvalidOperationException">No decoder was made.</exception>
    private static VideoToolboxDecoder Required(VideoToolboxDecoder? decoder) => decoder ?? throw new InvalidOperationException("No decoder.");

    /// <summary>Copies from no picture.</summary>
    /// <returns>The reason.</returns>
    private static unsafe string? CopyNothing()
    {
        void* none = null;
        return VideoToolboxDecoder.TryCopy(none, new(Side, Side, 0));
    }

    /// <summary>Copies a new small pixel buffer into a frame.</summary>
    /// <param name="layout">The layout of the buffer.</param>
    /// <param name="frameSide">The side of the frame.</param>
    /// <returns>Why it was not copied, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">CoreVideo made no buffer.</exception>
    private static unsafe string? Copy(uint layout, int frameSide)
    {
        void* buffer;
        var status = NativeMethods.CreatePixelBuffer(null, Side, Side, layout, null, &buffer);
        if (status != 0)
        {
            throw new InvalidOperationException($"No pixel buffer: {status}.");
        }

        try
        {
            return VideoToolboxDecoder.TryCopy(buffer, new(frameSide, frameSide, 0));
        }
        finally
        {
            CoreNative.CoreFoundationRelease(buffer);
        }
    }

    /// <summary>The CoreVideo function only these tests call.</summary>
    private static unsafe partial class NativeMethods
    {
        /// <summary>Native <c>CVPixelBufferCreate</c>.</summary>
        /// <param name="allocator">The allocator, or null.</param>
        /// <param name="width">The width.</param>
        /// <param name="height">The height.</param>
        /// <param name="format">The layout.</param>
        /// <param name="attributes">More attributes, or null.</param>
        /// <param name="buffer">Receives the buffer.</param>
        /// <returns>A CVReturn.</returns>
        [LibraryImport(CoreNative.CoreVideo, EntryPoint = "CVPixelBufferCreate")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
        internal static partial int CreatePixelBuffer(void* allocator, nint width, nint height, uint format, void* attributes, void** buffer);
    }
}
