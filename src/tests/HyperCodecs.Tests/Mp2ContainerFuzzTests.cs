// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged layer 1 and 2 files either fail to open or read to their end without throwing.</summary>
public sealed class Mp2ContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O4";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The most bytes of a random file.</summary>
    private const int MaximumRandomBytes = 4_096;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

    /// <summary>Checks that files with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture, with its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mp2-stereo-44100-192k.mp2")]
    [Arguments("mp2-built-padded-44100-224k.mp2")]
    [Arguments("mp1-stereo-44100-384k.mp1")]
    [Arguments("mp1-padded-44100-192k.mp1")]
    public async Task Open_DamagedFile_OpensOrNotWithoutThrowing(string name)
    {
        var file = await File.ReadAllBytesAsync(MpegAudioTestFiles.PathOf(name));
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new Mp2ContainerFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new Mp2ContainerFuzzDamage(edits, length))
            .Sample(damage => ReadAll(Damage(file, damage)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomBytes_OpensOrNotWithoutThrowing()
    {
        var random = Gen.Byte.Array[0, MaximumRandomBytes];
        random.Sample(ReadAll, seed: Seed, iter: Cases, threads: 1);
        await Assert.That(random).IsNotNull();
    }

    /// <summary>Applies a damage case to a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] file, Mp2ContainerFuzzDamage damage)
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

    /// <summary>Opens a file, reads every packet, and seeks; any exception fails the case.</summary>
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
        _ = container.ReadPacket(packet);
    }

    /// <summary>One byte changed in a damaged file.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record Mp2ContainerFuzzChange(int Position, byte Value);

    /// <summary>A damaged file: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record Mp2ContainerFuzzDamage(Mp2ContainerFuzzChange[] Changes, int Length);
}
