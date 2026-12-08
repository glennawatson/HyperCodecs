// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged Vorbis headers and packets fail only with <see cref="InvalidDataException"/>, or not at all.</summary>
public sealed class VorbisFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O6";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 1500;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 4;

    /// <summary>The packets decoded for each changed header.</summary>
    private const int PacketsPerCase = 4;

    /// <summary>The most bytes of a random packet.</summary>
    private const int MostRandomBytes = 120;

    /// <summary>Checks that headers with bytes changed give no decoder or a decoder that decodes the packets or refuses them as invalid data.</summary>
    /// <param name="name">The fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-stereo-44100.ogg")]
    [Arguments("vorbis-mono-22050.ogg")]
    [Arguments("vorbis-stereo-48000-low.ogg")]
    public async Task Create_ChangedHeaders_GiveNoDecoderOrDecodeSafely(string name)
    {
        var (track, packets) = Read(name);
        var configuration = track.Configuration.ToArray();
        var changes = Gen.Select(Gen.Int[0, configuration.Length - 1], Gen.Byte, static (position, value) => (position, value)).Array[1, MostChanges];
        changes.Sample(edits => DecodeAll(track with { Configuration = Change(configuration, edits) }, packets), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(packets.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that packets with bytes changed decode or are refused as invalid data.</summary>
    /// <param name="name">The fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-stereo-44100.ogg")]
    [Arguments("vorbis-mono-22050.ogg")]
    public async Task Decode_ChangedPackets_FailOnlyAsInvalidData(string name)
    {
        var (track, packets) = Read(name);
        var packet = packets[^1];
        var changes = Gen.Select(Gen.Int[0, packet.Length - 1], Gen.Byte, static (position, value) => (position, value)).Array[1, MostChanges];
        changes.Sample(edits => DecodeAll(track, [Change(packet, edits)]), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(packet.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random packets decode or are refused as invalid data.</summary>
    /// <param name="name">The fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vorbis-stereo-44100.ogg")]
    [Arguments("vorbis-mono-22050.ogg")]
    public async Task Decode_RandomPackets_FailOnlyAsInvalidData(string name)
    {
        var (track, packets) = Read(name);
        Gen.Byte.Array[0, MostRandomBytes].Sample(packet => DecodeAll(track, [packet]), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(packets.Count).IsGreaterThan(0);
    }

    /// <summary>Copies bytes with some changed.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="edits">The positions and values of the changes.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] Change(byte[] data, (int Position, byte Value)[] edits)
    {
        var copy = data.ToArray();
        foreach (var (position, value) in edits)
        {
            copy[position] = value;
        }

        return copy;
    }

    /// <summary>Reads the track and the first packets of a fixture.</summary>
    /// <param name="name">The fixture.</param>
    /// <returns>The track and the packets.</returns>
    private static (MediaTrack Track, List<byte[]> Packets) Read(string name)
    {
        using var container = Required.Value(MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)));
        var packet = new MediaPacket();
        var packets = new List<byte[]>();
        while (packets.Count < PacketsPerCase * PacketsPerCase && container.ReadPacket(packet))
        {
            packets.Add(packet.Data.ToArray());
        }

        return (container.Tracks[0], packets);
    }

    /// <summary>Makes a decoder from a track and decodes packets with it, accepting only invalid data as a failure.</summary>
    /// <param name="track">The track.</param>
    /// <param name="packets">The packets.</param>
    /// <returns>Always <see langword="true"/> when nothing but invalid data was thrown.</returns>
    private static bool DecodeAll(MediaTrack track, List<byte[]> packets)
    {
        using var decoder = AudioDecoders.Create(track);
        if (decoder is null)
        {
            return true;
        }

        var output = new PcmBuffer();
        var packet = new MediaPacket();
        foreach (var data in packets)
        {
            data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
            try
            {
                decoder.Decode(packet, output);
            }
            catch (InvalidDataException)
            {
                // Damage is allowed to make a packet invalid.
            }
        }

        return true;
    }
}
