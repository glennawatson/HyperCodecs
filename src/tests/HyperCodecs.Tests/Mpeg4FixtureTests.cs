// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks MPEG-4 Part 2 pictures against FFmpeg's, sample for sample. The reference pictures come from FFmpeg 9 run as
/// <c>-threads 1 -idct faani -flags +bitexact -pix_fmt yuv420p -fps_mode passthrough</c>. The <c>faani</c> transform is the
/// one the decoder reproduces: it is the only FFmpeg transform that is plain single precision arithmetic with round to nearest
/// even, so it can be written down exactly; the integer transforms (<c>simple</c>, <c>int</c>, <c>xvid</c>) differ from each
/// other by one on many samples. A single thread is needed because FFmpeg's frame threads give interlaced direct
/// prediction a motion table that belongs to another thread. The short header fixture is decoded by FFmpeg's H.263
/// decoder (<c>-c:v h263</c>), because FFmpeg's MPEG-4 decoder does not accept that syntax.
/// </summary>
public sealed class Mpeg4FixtureTests
{
    /// <summary>Checks that every feature fixture decodes to FFmpeg's pictures.</summary>
    /// <param name="name">The fixture name without its extension.</param>
    /// <param name="extension">The fixture's extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mpeg4-simple-ip", ".mp4")]
    [Arguments("mpeg4-four-vectors", ".mp4")]
    [Arguments("mpeg4-bframes", ".mp4")]
    [Arguments("mpeg4-qpel", ".mp4")]
    [Arguments("mpeg4-mpeg-quant", ".mp4")]
    [Arguments("mpeg4-custom-matrix", ".mp4")]
    [Arguments("mpeg4-interlaced", ".avi")]
    [Arguments("mpeg4-interlaced-alternate-scan", ".avi")]
    [Arguments("mpeg4-partitioned", ".mp4")]
    [Arguments("mpeg4-resync", ".mp4")]
    [Arguments("mpeg4-gmc", ".avi")]
    [Arguments("mpeg4-gmc-bframes", ".avi")]
    [Arguments("mpeg4-odd-size", ".mp4")]
    [Arguments("mpeg4-short-header", ".avi")]
    [Arguments("mpeg4-divx-packed", ".avi")]
    [Arguments("mpeg4-matroska-bframes", ".mkv")]
    [Arguments("mpeg4-transport-bframes", ".ts")]
    public Task Pictures_MatchTheReferenceSampleForSample(string name, string extension) => VideoFixtures.AssertPicturesMatchAsync(name, extension);
}
