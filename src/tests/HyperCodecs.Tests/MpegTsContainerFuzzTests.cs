// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged MPEG transport streams either fail to open or read to their end without throwing.</summary>
public sealed class MpegTsContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

    /// <summary>The fewest packets of a random file: as many as must be synced for the file to be read.</summary>
    private const int FewestRandomPackets = 3;

    /// <summary>The most packets of a random file.</summary>
    private const int MostRandomPackets = 12;

    /// <summary>The sync byte that starts every packet.</summary>
    private const byte SyncByte = 0x47;

    /// <summary>Checks that files with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ts-h264-aac")]
    [Arguments("ts-mpeg2-mp3")]
    [Arguments("ts-mpeg1")]
    public async Task Open_DamagedFile_OpensOrNotWithoutThrowing(string name)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.ts"));
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new MpegTsFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new MpegTsFuzzDamage(edits, length))
            .Sample(damage => ReadAll(Damage(file, damage)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random packets behind the sync byte, after a real program's tables, open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomPackets_OpensOrNotWithoutThrowing()
    {
        var tables = MpegTsTestStreams.Join(
            MpegTsTestStreams.Association(),
            MpegTsTestStreams.Map(
                new MpegTsTestStream(MpegTsTestTypes.H264, MpegTsTestStreams.FirstPacketIdentifier),
                new MpegTsTestStream(MpegTsTestTypes.AudioDataTransportStreamAac, MpegTsTestStreams.SecondPacketIdentifier)));
        var packet = Gen.Byte.Array[MpegTsTestStreams.PacketSize];
        packet.Array[FewestRandomPackets, MostRandomPackets].Sample(
            packets => ReadAll([.. tables, .. packets.SelectMany(Synced)]),
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(tables.Length).IsGreaterThan(0);
    }

    /// <summary>Gives a random packet the sync byte and one of the program's packet identifiers.</summary>
    /// <param name="random">The random packet.</param>
    /// <returns>The packet.</returns>
    private static byte[] Synced(byte[] random)
    {
        random[0] = SyncByte;
        random[1] = (byte)(random[1] & MpegTsTestTypes.StartFlag);
        random[2] = (byte)((random[2] & 1) == 0 ? MpegTsTestStreams.FirstPacketIdentifier : MpegTsTestStreams.SecondPacketIdentifier);
        random[1] |= MpegTsTestStreams.FirstPacketIdentifier >> MpegTsTestTypes.ByteBits;
        return random;
    }

    /// <summary>Applies a damage case to a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] file, MpegTsFuzzDamage damage)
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
    private sealed record MpegTsFuzzChange(int Position, byte Value);

    /// <summary>A damaged file: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record MpegTsFuzzDamage(MpegTsFuzzChange[] Changes, int Length);
}
