// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Runs repeatable damaged-file and random-content cases against the container readers.</summary>
internal static class ContainerFuzzCases
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each run.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

    /// <summary>The longest random file.</summary>
    private const int LongestRandomFile = 384;

    /// <summary>Reads a fixture file.</summary>
    /// <param name="name">The fixture name, with its extension.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] ReadFixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>Changes some bytes of a file and cuts off its end, then opens and reads the result; only a format error is allowed.</summary>
    /// <param name="file">The undamaged file.</param>
    internal static void CheckDamagedFiles(byte[] file) => CheckDamagedFiles(file, Seed, Cases);

    /// <summary>Replays the single damaged file that a seed made once, so a failure found earlier stays fixed.</summary>
    /// <param name="file">The undamaged file.</param>
    /// <param name="seed">The CsCheck seed that reported the failure.</param>
    internal static void CheckDamagedFile(byte[] file, string seed) => CheckDamagedFiles(file, seed, 1);

    /// <summary>Opens and reads files made of a valid start followed by random bytes; only a format error is allowed.</summary>
    /// <param name="start">The valid start of the file.</param>
    internal static void CheckRandomContent(byte[] start) =>
        Gen.Byte.Array[0, LongestRandomFile].Sample(content => ReadAll([.. start, .. content]), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Opens a file, reads every packet and seeks; a format error ends the case, any other exception fails it.</summary>
    /// <param name="file">The file.</param>
    internal static void ReadAll(byte[] file)
    {
        try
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
            _ = container.Seek(TimeSpan.Zero);
            while (container.ReadPacket(packet))
            {
                _ = packet.Data.Length;
            }
        }
        catch (InvalidDataException)
        {
            // A damaged file may be rejected with a format error at any point.
        }
    }

    /// <summary>Changes some bytes of a file and cuts off its end, then opens and reads the result; only a format error is allowed.</summary>
    /// <param name="file">The undamaged file.</param>
    /// <param name="seed">The CsCheck seed.</param>
    /// <param name="cases">The number of damaged files to try.</param>
    private static void CheckDamagedFiles(byte[] file, string seed, int cases)
    {
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new Change(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new Damage(edits, length))
            .Sample(damage => ReadAll(Apply(file, damage)), seed: seed, iter: cases, threads: 1);
    }

    /// <summary>Applies a damage case to a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Apply(byte[] file, Damage damage)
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

    /// <summary>One byte changed in a damaged file.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record Change(int Position, byte Value);

    /// <summary>A damaged file: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record Damage(Change[] Changes, int Length);
}
