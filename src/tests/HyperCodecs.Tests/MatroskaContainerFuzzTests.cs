// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged Matroska and WebM files either fail to open or read without anything but a format error.</summary>
public sealed class MatroskaContainerFuzzTests
{
    /// <summary>Checks that files with bytes changed and their ends cut off open or are rejected with a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("av-h264-aac-text.mkv")]
    [Arguments("aac-stereo-44100.mkv")]
    [Arguments("flac-stereo-44100.mkv")]
    [Arguments("mkv-mp1-stereo.mkv")]
    [Arguments("mpeg4-matroska-bframes.mkv")]
    [Arguments("opus-stereo-music.webm")]
    [Arguments("vorbis-stereo-44100.webm")]
    public async Task Open_DamagedFile_OpensOrIsRejectedWithAFormatError(string name)
    {
        var file = ContainerFuzzCases.ReadFixture(name);
        ContainerFuzzCases.CheckDamagedFiles(file);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Replays damaged files that once broke the reader: a number element or a block cut short or without a size, or a small element that the end of the file cuts off.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <param name="seed">The seed that reported the failure.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mkv-mp1-stereo.mkv", "7QRVgTCZhkm9")]
    [Arguments("opus-stereo-music.webm", "8w_bo5LiYzie")]
    [Arguments("mpeg4-matroska-bframes.mkv", "41SyosqNXbR3")]
    [Arguments("aac-stereo-44100.mkv", "bZVjziPsGOT4")]
    [Arguments("vorbis-stereo-44100.webm", "bifAmiSMPdg5")]
    [Arguments("flac-stereo-44100.mkv", "emdbZh1JKxl9")]
    public async Task Open_FormerFailure_OpensOrIsRejectedWithAFormatError(string name, string seed)
    {
        var file = ContainerFuzzCases.ReadFixture(name);
        ContainerFuzzCases.CheckDamagedFile(file, seed);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind an EBML header open or are rejected with a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrIsRejectedWithAFormatError()
    {
        byte[] start = [0x1A, 0x45, 0xDF, 0xA3, 0x84, 0x42, 0x82, 0x81, 0x77];
        ContainerFuzzCases.CheckRandomContent(start);
        await Assert.That(start.Length).IsGreaterThan(0);
    }
}
