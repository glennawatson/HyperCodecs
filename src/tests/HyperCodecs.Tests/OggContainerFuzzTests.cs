// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged Ogg files either fail to open or read without anything but a format error.</summary>
public sealed class OggContainerFuzzTests
{
    /// <summary>Checks that files with bytes changed and their ends cut off open or are rejected with a format error.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-mono-22050.ogg")]
    [Arguments("vorbis-stereo-44100.ogg")]
    [Arguments("vorbis-stereo-48000-low.ogg")]
    [Arguments("opus-stereo-music.opus")]
    [Arguments("opus-mono-voip.opus")]
    [Arguments("celt-stereo-10ms.opus")]
    public async Task Open_DamagedFile_OpensOrIsRejectedWithAFormatError(string name)
    {
        var file = ContainerFuzzCases.ReadFixture(name);
        ContainerFuzzCases.CheckDamagedFiles(file);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Replays damaged files that once broke the reader: a page body cut short, and granule positions that overflow a duration.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <param name="seed">The seed that reported the failure.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("opus-mono-voip.opus", "0Pobdns9yWkk")]
    [Arguments("celt-stereo-10ms.opus", "27bFCKZRCgPm")]
    [Arguments("opus-mono-voip.opus", "0GE1SbzIrq32")]
    [Arguments("vorbis-mono-22050.ogg", "bKnN83DzHKh5")]
    public async Task Open_FormerFailure_OpensOrIsRejectedWithAFormatError(string name, string seed)
    {
        var file = ContainerFuzzCases.ReadFixture(name);
        ContainerFuzzCases.CheckDamagedFile(file, seed);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a capture pattern open or are rejected with a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrIsRejectedWithAFormatError()
    {
        byte[] start = [0x4F, 0x67, 0x67, 0x53, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0];
        ContainerFuzzCases.CheckRandomContent(start);
        await Assert.That(start.Length).IsGreaterThan(0);
    }
}
