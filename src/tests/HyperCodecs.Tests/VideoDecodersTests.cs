// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how many pictures a track lets come out of order.</summary>
public sealed class VideoDecodersTests
{
    /// <summary>The side of the test tracks.</summary>
    private const int Side = 16;

    /// <summary>Checks that every video coding is asked for its depth, which is never below the failure value.</summary>
    /// <param name="codec">The coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaCodec.H264)]
    [Arguments(MediaCodec.H265)]
    [Arguments(MediaCodec.Ffv1)]
    [Arguments(MediaCodec.Vp8)]
    [Arguments(MediaCodec.Vp9)]
    [Arguments(MediaCodec.H263)]
    [Arguments(MediaCodec.SorensonSpark)]
    [Arguments(MediaCodec.Av1)]
    [Arguments(MediaCodec.MotionJpeg)]
    [Arguments(MediaCodec.MotionJpeg2000)]
    [Arguments(MediaCodec.Mpeg1Video)]
    [Arguments(MediaCodec.Mpeg2Video)]
    [Arguments(MediaCodec.Vp6)]
    [Arguments(MediaCodec.Vp6Flash)]
    [Arguments(MediaCodec.Vp6Alpha)]
    [Arguments(MediaCodec.Mpeg4Visual)]
    [Arguments(MediaCodec.ScreenVideo)]
    [Arguments(MediaCodec.ScreenVideo2)]
    public async Task ReorderDepth_VideoCoding_IsAtLeastTheFailureValue(MediaCodec codec)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, codec, 0, 0, 0, Side, Side, default);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsGreaterThanOrEqualTo(-1);
    }

    /// <summary>Checks that a track that is not video, or has no picture coding, has no depth.</summary>
    /// <param name="kind">The kind of track.</param>
    /// <param name="codec">The coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaTrackKind.Audio, MediaCodec.H264)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Opus)]
    public async Task ReorderDepth_NotAPictureTrack_IsMinusOne(MediaTrackKind kind, MediaCodec codec)
    {
        var track = new MediaTrack(0, kind, codec, 0, 0, 0, Side, Side, default);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(-1);
    }
}
