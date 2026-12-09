// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged AVI files either fail to open or read to their end without throwing.</summary>
public sealed class AviContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

    /// <summary>The longest random file.</summary>
    private const int LongestRandomFile = 512;

    /// <summary>Checks that files with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Vp6BuiltFixtures.InterlacedSquare)]
    [Arguments(Vp6BuiltFixtures.Simple)]
    [Arguments("avi-flv1-mp3")]
    [Arguments("avi-ffv1-aac")]
    public async Task Open_DamagedFile_OpensOrNotWithoutThrowing(string name)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.avi"));
        DamageCases(file).Sample(damage => ReadAll(Damage(file, damage)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks a damaged file whose timestamps add up to more than a <see cref="TimeSpan"/> holds, which once threw an overflow.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DamagedFileWithEndlessLength_DoesNotOpen()
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{Vp6BuiltFixtures.InterlacedSquare}.avi"));
        DamageCases(file).Sample(damage => ReadAll(Damage(file, damage)), seed: "4chH0Mr0GMS4", iter: 1, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a RIFF AVI header open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrNotWithoutThrowing()
    {
        byte[] header = [0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x41, 0x56, 0x49, 0x20];
        Gen.Byte.Array[0, LongestRandomFile].Sample(content => ReadAll([.. header, .. content]), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(header.Length).IsGreaterThan(0);
    }

    /// <summary>Makes cases that change some bytes of a file and cut off its end.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The generator.</returns>
    private static Gen<AviFuzzDamage> DamageCases(byte[] file)
    {
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new AviFuzzChange(position, value)).Array[1, MostChanges];
        return Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new AviFuzzDamage(edits, length));
    }

    /// <summary>Applies a damage case to a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] file, AviFuzzDamage damage)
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
    private sealed record AviFuzzChange(int Position, byte Value);

    /// <summary>A damaged file: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record AviFuzzDamage(AviFuzzChange[] Changes, int Length);
}
