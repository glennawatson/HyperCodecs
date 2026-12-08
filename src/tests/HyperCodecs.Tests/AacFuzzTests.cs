// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged AAC files and frames fail only with <see cref="InvalidDataException"/>, or not at all.</summary>
public sealed class AacFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O5";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 300;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The most bytes of a random frame.</summary>
    private const int MostRandomBytes = 200;

    /// <summary>The most frames of the file that are used.</summary>
    private const int UsedBytes = 12_000;

    /// <summary>Checks that an ADTS file with bytes changed and its end cut off opens or not, and decodes or fails as invalid data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DamagedAdtsFile_OpensOrFailsAsInvalidData()
    {
        var file = await UsedFile();
        var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => (position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[1, file.Length], static (edits, length) => (edits, length))
            .Sample(damage => ReadEverything(Damage(file, damage.edits, damage.length)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsEqualTo(UsedBytes);
    }

    /// <summary>Checks that frames with bytes changed decode or fail as invalid data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedFrames_FailOnlyAsInvalidData()
    {
        var file = await UsedFile();
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        var frame = packet.Data.ToArray();
        var changes = Gen.Select(Gen.Int[0, frame.Length - 1], Gen.Byte, static (position, value) => (position, value)).Array[1, MostChanges];
        changes.Sample(edits => DecodeFrame(container.Tracks[0], Damage(frame, edits, frame.Length)), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks that random bytes decode or fail as invalid data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomFrames_FailOnlyAsInvalidData()
    {
        var file = await UsedFile();
        using var container = Required.Value(MediaContainers.Open(new MemoryStream(file)));
        var track = container.Tracks[0];
        Gen.Byte.Array[0, MostRandomBytes].Sample(frame => DecodeFrame(track, frame), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(track.Channels).IsGreaterThan(0);
    }

    /// <summary>Reads the start of the test file.</summary>
    /// <returns>The bytes.</returns>
    private static async Task<byte[]> UsedFile() =>
        (await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "aac-lc-stereo-44100.aac"))).AsMemory(0, UsedBytes).ToArray();

    /// <summary>Copies bytes with some changed and the end cut off.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="edits">The positions and values of the changes.</param>
    /// <param name="length">The length to keep.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] data, (int Position, byte Value)[] edits, int length)
    {
        var copy = data.AsSpan(0, Math.Min(length, data.Length)).ToArray();
        foreach (var (position, value) in edits)
        {
            if (position < copy.Length)
            {
                copy[position] = value;
            }
        }

        return copy;
    }

    /// <summary>Decodes one frame, accepting only invalid data as a failure.</summary>
    /// <param name="track">The track.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>Always <see langword="true"/> when nothing but invalid data was thrown.</returns>
    private static bool DecodeFrame(MediaTrack track, byte[] frame)
    {
        using var decoder = AudioDecoders.Create(track);
        var packet = new MediaPacket();
        frame.CopyTo(packet.Begin(0, frame.Length, 0, 0, true));
        try
        {
            decoder?.Decode(packet, new());
        }
        catch (InvalidDataException)
        {
            // Damage is allowed to make a frame invalid.
        }

        return true;
    }

    /// <summary>Opens a file, reads every packet and decodes it, accepting only invalid data as a failure.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>Always <see langword="true"/> when nothing but invalid data was thrown.</returns>
    private static bool ReadEverything(byte[] file)
    {
        using var container = MediaContainers.Open(new MemoryStream(file));
        if (container is null)
        {
            return true;
        }

        using var decoder = AudioDecoders.Create(container.Tracks[0]);
        var packet = new MediaPacket();
        var output = new PcmBuffer();
        while (container.ReadPacket(packet))
        {
            try
            {
                decoder?.Decode(packet, output);
            }
            catch (InvalidDataException)
            {
                // Damage is allowed to make a frame invalid.
            }
        }

        return true;
    }
}
