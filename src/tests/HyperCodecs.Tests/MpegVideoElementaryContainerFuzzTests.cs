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

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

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
        Gen.Select(
            Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new Change(position, value)).Array[1, MostChanges],
            Gen.Int[1, file.Length],
            static (edits, length) => new Damage(edits, length))
            .Sample(damage => ReadAll(Apply(file, damage)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a sequence start code open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrNotWithoutThrowing()
    {
        byte[] header = [0, 0, 1, 0xB3];
        Gen.Byte.Array[0, LongestRandomFile].Sample(content => ReadAll([.. header, .. content]), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(header.Length).IsGreaterThan(0);
    }

    /// <summary>Applies a damage case to a copy of a stream.</summary>
    /// <param name="file">The stream.</param>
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

    /// <summary>Opens a stream and reads every packet; any exception fails the case.</summary>
    /// <param name="file">The stream.</param>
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

    /// <summary>One byte changed in a damaged stream.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record Change(int Position, byte Value);

    /// <summary>A damaged stream: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record Damage(Change[] Changes, int Length);
}
