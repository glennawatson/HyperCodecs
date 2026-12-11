// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged elementary MPEG video streams either fail to open or read to their end without throwing.</summary>
public sealed class MpegVideoElementaryContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The longest random file.</summary>
    private const int LongestRandomFile = 256;

    /// <summary>Checks that streams with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture the stream is taken from, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("avi-mpeg2.avi")]
    [Arguments("avi-mpeg1-alaw.avi")]
    public async Task Open_DamagedStream_OpensOrNotWithoutThrowing(string name)
    {
        var file = MpegVideoTestPackets.ElementaryStream(name);
        ContainerFuzzCases.DamagedFiles(file)
            .Sample(static damage => ContainerFuzzCases.ReadAndSeek(damage.Apply(), CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a sequence start code open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrNotWithoutThrowing()
    {
        byte[] header = [0, 0, 1, 0xB3];
        Gen.Byte.Array[0, LongestRandomFile].Sample(content => ContainerFuzzCases.ReadAndSeek([.. header, .. content], CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(header.Length).IsGreaterThan(0);
    }
}
