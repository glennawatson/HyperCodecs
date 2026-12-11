// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using static HyperCodecs.Tests.MpegProgramTestStreams;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged MPEG program streams either fail to open or read to their end without throwing.</summary>
public sealed class MpegProgramContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The fewest packets of a random program.</summary>
    private const int FewestRandomPackets = 1;

    /// <summary>The most packets of a random program.</summary>
    private const int MostRandomPackets = 12;

    /// <summary>The most bytes of a random packet's body.</summary>
    private const int LongestRandomBody = 300;

    /// <summary>The largest 33-bit presentation time.</summary>
    private const long MaximumTimestamp = (1L << 33) - 1;

    /// <summary>The stream identifiers a random packet may have: the ones this library reads and a few it skips.</summary>
    private static readonly byte[] RandomIdentifiers =
    [
        VideoIdentifier,
        SecondVideoIdentifier,
        AudioIdentifier,
        PrivateStream1,
        PaddingIdentifier,
        MapIdentifier,
        PrivateStream2,
        SystemHeaderIdentifier,
        DirectoryIdentifier
    ];

    /// <summary>Checks that files with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ps-mpeg1-mp2")]
    [Arguments("ps-mpeg2-mp3")]
    [Arguments("ps-mpeg2-ac3")]
    [Arguments("ps-mpeg2-lpcm")]
    [Arguments("ps-h264-mp2")]
    public async Task Open_DamagedFile_OpensOrNotWithoutThrowing(string name)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.mpg"));
        ContainerFuzzCases.DamagedFiles(file)
            .Sample(static damage => ContainerFuzzCases.ReadAndSeek(damage.Apply(), CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random packets after a real pack header, with the identifiers of streams this library reads, open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomPackets_OpensOrNotWithoutThrowing()
    {
        var raw = Gen.Select(Gen.Int[0, RandomIdentifiers.Length - 1], Gen.Byte.Array[0, LongestRandomBody], static (identifier, body) => Packet(RandomIdentifiers[identifier], body));
        var timed = Gen.Select(
            Gen.Int[0, RandomIdentifiers.Length - 1],
            Gen.Long[0, MaximumTimestamp],
            Gen.Byte.Array[0, LongestRandomBody],
            static (identifier, time, payload) => PacketizedElementaryStream(RandomIdentifiers[identifier], time, payload));
        Gen.OneOf(raw, timed).Array[FewestRandomPackets, MostRandomPackets].Sample(
            static packets => ContainerFuzzCases.ReadAndSeek([.. Pack(), .. packets.SelectMany(static part => Join(part, Pack()))], CancellationToken.None),
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(RandomIdentifiers.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes after a pack header open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomBytes_OpensOrNotWithoutThrowing()
    {
        Gen.Byte.Array[0, LongestRandomBody].Sample(static body => ContainerFuzzCases.ReadAndSeek(Join(Pack(), body), CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(Pack().Length).IsGreaterThan(0);
    }
}
