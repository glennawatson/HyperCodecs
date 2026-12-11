// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Exercises truncated and bit-flipped MPEG-4 Part 2 pictures and random bytes.</summary>
public sealed class Mpeg4DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of examples per property.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes of random data tried as a packet.</summary>
    private const int LongestRandomPacket = 96;

    /// <summary>Checks that one damaged picture in a clip only ever gives whole frames or a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mpeg4-simple-ip.mp4")]
    [Arguments("mpeg4-bframes.mp4")]
    [Arguments("mpeg4-qpel.mp4")]
    [Arguments("mpeg4-partitioned.mp4")]
    [Arguments("mpeg4-resync.mp4")]
    [Arguments("mpeg4-interlaced.avi")]
    [Arguments("mpeg4-gmc.avi")]
    [Arguments("mpeg4-short-header.avi")]
    [Arguments("mpeg4-divx-packed.avi")]
    public async Task Decode_DamagedPicture_GivesWholeFramesOrAFormatError(string name) =>
        await Assert.That(MpegVideoFuzzChecks.SampleDamagedPictures(name, Seed, Cases)).IsGreaterThan(0);

    /// <summary>Checks that random bytes after a valid layer header only ever give whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomPacket_GivesWholeFramesOrAFormatError()
    {
        var track = Mpeg4TestStreams.Track(new());
        var rejected = 0;
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data =>
            {
                var outcome = MpegVideoFuzzChecks.Decode(track, [0, 0, 1, Mpeg4TestPlane.StartCode, .. data]);
                rejected += outcome == MpegVideoFuzzOutcome.Rejected ? 1 : 0;
                return outcome != MpegVideoFuzzOutcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that random configuration bytes only ever give a decoder or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_RandomConfiguration_GivesADecoderOrAFormatError()
    {
        var rejected = 0;
        Gen.Byte.Array[0, LongestRandomPacket].Sample(
            data =>
            {
                var outcome = MpegVideoFuzzChecks.Decode(new(0, MediaTrackKind.Video, MediaCodec.Mpeg4Visual, 0, 0, 0, 0, 0, data), data);
                rejected += outcome == MpegVideoFuzzOutcome.Rejected ? 1 : 0;
                return outcome != MpegVideoFuzzOutcome.Broken;
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }
}
