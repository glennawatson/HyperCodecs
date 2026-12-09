// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Containers.Asf;
using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged ASF files either fail to open or read to their end without throwing.</summary>
public sealed class AsfContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The parts the duration is split into to find a seek target in the middle.</summary>
    private const int Halves = 2;

    /// <summary>The fewest packets of a random file.</summary>
    private const int FewestRandomPackets = 1;

    /// <summary>The most packets of a random file.</summary>
    private const int MostRandomPackets = 8;

    /// <summary>The most payloads of a random packet.</summary>
    private const int MostPayloads = 3;

    /// <summary>The most bytes of a random payload.</summary>
    private const int MostPayloadBytes = 40;

    /// <summary>The largest stream number a random payload names: the standard files' two streams and one that does not exist.</summary>
    private const int LastStream = 3;

    /// <summary>The largest object number a random payload names.</summary>
    private const int LastObject = 3;

    /// <summary>The largest object size a random payload states, which lets objects span payloads.</summary>
    private const int LargestObject = 80;

    /// <summary>The largest offset into an object a random payload states.</summary>
    private const uint LargestOffset = 80;

    /// <summary>The largest presentation time a random payload states, in milliseconds.</summary>
    private const int LargestTime = 3000;

    /// <summary>The most bytes of a random index object's body.</summary>
    private const int MostIndexBytes = 200;

    /// <summary>The seconds of the later seeks.</summary>
    private const double LaterSeek = 1.5;

    /// <summary>Checks that files with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("asf-h264-mp3")]
    [Arguments("asf-mjpeg-pcm")]
    [Arguments("asf-mpeg4-mp3")]
    [Arguments("asf-mpeg2-mp3")]
    [Arguments("asf-small-packets")]
    public async Task Open_DamagedFile_OpensOrNotWithoutThrowing(string name)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.asf"));
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new AsfFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => new AsfFuzzDamage(edits, length))
            .Sample(damage => ReadEverything(Damage(file, damage)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random payloads in valid packets, with sizes and offsets that make fragments join or not, read without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomPayloads_ReadsWithoutThrowing()
    {
        var payload = Gen.Select(
            Gen.Int[0, LastStream],
            Gen.Int[0, LastObject],
            Gen.Select(Gen.UInt[0, LargestOffset], Gen.Int[0, LargestObject], Gen.Int[0, LargestTime], static (offset, size, time) => new AsfFuzzObject(offset, size, time)),
            Gen.Byte.Array[0, MostPayloadBytes],
            static (stream, objectNumber, shape, data) => new AsfFuzzPayload(stream, objectNumber, shape, data));
        var packet = payload.Array[1, MostPayloads];
        packet.Array[FewestRandomPackets, MostRandomPackets].Sample(static packets => ReadEverything(Standard([.. packets.Select(Build)])), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(packet).IsNotNull();
    }

    /// <summary>Checks that random bytes as an index object after a valid data object open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomIndexBytes_ReadsWithoutThrowing()
    {
        var packet = Packet(AsfTestPacketLayout.MultiplePayloads(PacketSize), Whole(VideoNumber, true, 0, 0, new byte[MostPayloadBytes]));
        var data = DataObject(packet);
        Gen.Byte.Array[0, MostIndexBytes].Sample(
            body =>
            {
                ReadEverything(Join(StandardHeader(), data, AsfTestWriter.Object(AsfGuids.SimpleIndex, body)));
                ReadEverything(Join(StandardHeader(), data, AsfTestWriter.Object(AsfGuids.Index, body)));
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
        await Assert.That(data.Length).IsGreaterThan(0);
    }

    /// <summary>Builds a packet from the random payloads, which are few and short enough to fit.</summary>
    /// <param name="payloads">The payloads.</param>
    /// <returns>The packet.</returns>
    private static byte[] Build(AsfFuzzPayload[] payloads)
    {
        var built = new byte[payloads.Length][];
        for (var index = 0; index < built.Length; index++)
        {
            var payload = payloads[index];
            built[index] = Payload(payload.Stream, true, payload.ObjectNumber, payload.Shape.Offset, payload.Shape.ObjectSize, payload.Shape.TimeMilliseconds, payload.Data);
        }

        return Packet(AsfTestPacketLayout.MultiplePayloads(PacketSize), built);
    }

    /// <summary>Applies a damage case to a copy of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] file, AsfFuzzDamage damage)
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

    /// <summary>Opens a file, reads every packet and seeks; any exception fails the case.</summary>
    /// <param name="file">The file.</param>
    private static void ReadEverything(byte[] file)
    {
        using var container = TryOpen(file);
        if (container is null)
        {
            return;
        }

        _ = ReadAll(container);
        _ = container.Seek(container.Duration / Halves);
        _ = container.Seek(TimeSpan.FromSeconds(LaterSeek));
        _ = ReadAll(container);
    }

    /// <summary>One byte changed in a damaged file.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record AsfFuzzChange(int Position, byte Value);

    /// <summary>A damaged file: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record AsfFuzzDamage(AsfFuzzChange[] Changes, int Length);

    /// <summary>The timing and place of a random payload in its object.</summary>
    /// <param name="Offset">Where the payload's data lies in the object.</param>
    /// <param name="ObjectSize">The bytes in the whole object.</param>
    /// <param name="TimeMilliseconds">The object's presentation time.</param>
    private sealed record AsfFuzzObject(uint Offset, int ObjectSize, int TimeMilliseconds);

    /// <summary>A random payload.</summary>
    /// <param name="Stream">The stream number.</param>
    /// <param name="ObjectNumber">The object number.</param>
    /// <param name="Shape">The payload's place and timing.</param>
    /// <param name="Data">The payload's data.</param>
    private sealed record AsfFuzzPayload(int Stream, int ObjectNumber, AsfFuzzObject Shape, byte[] Data);
}
