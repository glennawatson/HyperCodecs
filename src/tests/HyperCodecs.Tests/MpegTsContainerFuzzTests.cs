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
        ContainerFuzzCases.DamagedFiles(file)
            .Sample(static damage => ContainerFuzzCases.ReadAndSeek(damage.Apply(), CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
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
            packets => ContainerFuzzCases.ReadAndSeek([.. tables, .. packets.SelectMany(Synced)], CancellationToken.None),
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
}
