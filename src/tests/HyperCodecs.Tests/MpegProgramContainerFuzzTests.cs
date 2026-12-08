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

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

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
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new MpegProgramFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new MpegProgramFuzzDamage(edits, length))
            .Sample(damage => ReadAll(Damage(file, damage)), seed: Seed, iter: Cases, threads: 1);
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
            static packets => ReadAll([.. Pack(), .. packets.SelectMany(static part => Join(part, Pack()))]),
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
        Gen.Byte.Array[0, LongestRandomBody].Sample(static body => ReadAll(Join(Pack(), body)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(Pack().Length).IsGreaterThan(0);
    }

    /// <summary>Applies a damage case to a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] file, MpegProgramFuzzDamage damage)
    {
        var copy = file.AsSpan(0, damage.Length).ToArray();
        foreach (var change in damage.Changes)
        {
            if (change.Position < copy.Length)
            {
                copy[change.Position] = change.Value;
            }
        }

        return copy;
    }

    /// <summary>Opens a file and reads every packet; any exception fails the case.</summary>
    /// <param name="file">The file.</param>
    private static void ReadAll(byte[] file)
    {
        using var container = MediaContainers.Open(new MemoryStream(file));
        if (container is null)
        {
            return;
        }

        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            _ = container.Duration;
        }

        _ = container.Seek(container.Duration / Halves);
    }

    /// <summary>One byte changed in a damaged file.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record MpegProgramFuzzChange(int Position, byte Value);

    /// <summary>A damaged file: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record MpegProgramFuzzDamage(MpegProgramFuzzChange[] Changes, int Length);
}
