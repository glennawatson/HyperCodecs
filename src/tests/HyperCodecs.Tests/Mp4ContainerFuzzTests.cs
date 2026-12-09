// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged MP4 files either fail to open or read without anything but a format error.</summary>
public sealed class Mp4ContainerFuzzTests
{
    /// <summary>Checks that files with bytes changed and their ends cut off open or are rejected with a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("aac-lc-stereo-fragmented.mp4")]
    [Arguments("av-h264-aac-text.mp4")]
    [Arguments("mpeg4-simple-ip.mp4")]
    [Arguments("mpeg4-bframes.mp4")]
    [Arguments("flac-stereo-44100.mp4")]
    [Arguments("opus-stereo-music.mp4")]
    [Arguments("mp3-stereo-44100.mp4")]
    [Arguments("mp4-mp2-stereo.mp4")]
    public async Task Open_DamagedFile_OpensOrIsRejectedWithAFormatError(string name)
    {
        var file = ContainerFuzzCases.ReadFixture(name);
        ContainerFuzzCases.CheckDamagedFiles(file);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Replays a damaged file that once broke the reader: a sample with a negative offset.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FormerFailure_OpensOrIsRejectedWithAFormatError()
    {
        var file = ContainerFuzzCases.ReadFixture("aac-lc-stereo-fragmented.mp4");
        ContainerFuzzCases.CheckDamagedFile(file, "fU2SU4CwqXm6");
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a file type box open or are rejected with a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrIsRejectedWithAFormatError()
    {
        byte[] start = [0, 0, 0, 0x14, 0x66, 0x74, 0x79, 0x70, 0x69, 0x73, 0x6F, 0x6D, 0, 0, 0, 0, 0x69, 0x73, 0x6F, 0x6D];
        ContainerFuzzCases.CheckRandomContent(start);
        await Assert.That(start.Length).IsGreaterThan(0);
    }
}
