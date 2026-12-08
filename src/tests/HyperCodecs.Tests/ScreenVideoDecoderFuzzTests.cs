// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Compat;
using HyperCodecs.Video.ScreenVideo;

namespace HyperCodecs.Tests;

/// <summary>Exercises damaged Screen Video packets, which may only be refused with <see cref="InvalidDataException"/> and must leave the decoder able to start again.</summary>
public sealed class ScreenVideoDecoderFuzzTests
{
    /// <summary>The repeatable CsCheck seed.</summary>
    private const string Seed = "0N0ScreenVid";

    /// <summary>The number of cases to sample.</summary>
    private const int Cases = 256;

    /// <summary>The most bytes of random block data.</summary>
    private const int MaximumRandomBytes = 400;

    /// <summary>The side of the picture random block data follows a header for.</summary>
    private const int Side = 32;

    /// <summary>The block side of the same picture.</summary>
    private const int BlockSide = 16;

    /// <summary>Gets the fixtures whose packets are damaged.</summary>
    private static string[] Fixtures =>
    [
        "flv-screenvideo-v1",
        "flv-screenvideo2-truecolor",
        "flv-screenvideo2-hybrid",
        "flv-screenvideo2-palette",
    ];

    /// <summary>Damages one packet of a real stream, after the packets that come before it decode untouched.</summary>
    /// <param name="cancellationToken">Cancels generated test cases.</param>
    /// <returns>The asynchronous sampling operation.</returns>
    [Test]
    public Task Decode_DamagedFixturePacket_IsRefusedOrBounded(CancellationToken cancellationToken)
    {
        var streams = Fixtures.Select(LoadStream).ToArray();
        var packetCount = streams[0].Packets.Count;
        var picks = Gen.Int[0, int.MaxValue];
        var generator = Gen.Select(
            Gen.Int[0, streams.Length - 1],
            Gen.Int[0, packetCount - 1],
            picks,
            picks,
            Gen.Byte,
            static (stream, packet, length, offset, value) => new Damage(stream, packet, length, offset, value));
        return generator
            .SampleAsync(damage => CheckDamageAsync(streams[damage.Stream], damage, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Feeds random block data after a valid header, as a key packet and as an inter packet.</summary>
    /// <param name="isVersionTwo">Whether the data is for version 2.</param>
    /// <param name="cancellationToken">Cancels generated test cases.</param>
    /// <returns>The asynchronous sampling operation.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task Decode_RandomBlockData_IsRefusedOrBounded(bool isVersionTwo, CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, MaximumRandomBytes].SampleAsync(data => CheckRandomAsync(isVersionTwo, data, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Feeds random priming bytes and random deflate data to the expander.</summary>
    /// <param name="cancellationToken">Cancels generated test cases.</param>
    /// <returns>The asynchronous sampling operation.</returns>
    [Test]
    public Task Inflate_RandomData_IsRefusedOrBounded(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[0, MaximumRandomBytes], Gen.Byte.Array[0, MaximumRandomBytes], static (primer, data) => new RandomBytes(primer, data))
            .SampleAsync(sample => CheckInflateAsync(sample.Primer, sample.Data, cancellationToken), seed: Seed, iter: Cases, threads: 1);

    /// <summary>Reads every video packet of a fixture.</summary>
    /// <param name="name">The fixture name.</param>
    /// <returns>The track and copies of the packets.</returns>
    /// <exception cref="InvalidDataException">The fixture did not open.</exception>
    private static FixtureStream LoadStream(string name)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.flv")) ?? throw new InvalidDataException($"{name} did not open.");
        var track = container.Tracks[container.FindTrack(MediaTrackKind.Video)];
        List<byte[]> packets = [];
        List<bool> keys = [];
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            packets.Add(packet.Data.ToArray());
            keys.Add(packet.IsKey);
        }

        return new(track, packets, keys);
    }

    /// <summary>Decodes the packets before the damaged one, then the damaged one, then a clean restart.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="damage">Which packet to damage and how.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous assertions.</returns>
    /// <exception cref="InvalidOperationException">The track has no decoder.</exception>
    private static async Task CheckDamageAsync(FixtureStream stream, Damage damage, CancellationToken cancellationToken)
    {
        using var decoder = VideoDecoders.Create(stream.Track) as ScreenVideoDecoder ?? throw new InvalidOperationException("The track has no Screen Video decoder.");
        List<VideoFrame> frames = [];
        for (var index = 0; index < damage.Packet; index++)
        {
            decoder.Decode(ScreenVideoDecoding.Packet(stream.Packets[index], stream.Keys[index]), frames, cancellationToken);
        }

        var bytes = stream.Packets[damage.Packet][..(damage.Length % (stream.Packets[damage.Packet].Length + 1))];
        if (bytes.Length > 0)
        {
            bytes[damage.Offset % bytes.Length] ^= damage.Value;
        }

        frames.Clear();
        Decode(decoder, ScreenVideoDecoding.Packet(bytes, stream.Keys[damage.Packet]), frames, cancellationToken);
        foreach (var frame in frames)
        {
            await Assert.That(frame.Y.Length).IsEqualTo(frame.Width * frame.Height);
        }

        decoder.Reset();
        frames.Clear();
        decoder.Decode(ScreenVideoDecoding.Packet(stream.Packets[0], true), frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Decodes random block data behind a valid header.</summary>
    /// <param name="isVersionTwo">Whether the data is for version 2.</param>
    /// <param name="data">The random bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task CheckRandomAsync(bool isVersionTwo, byte[] data, CancellationToken cancellationToken)
    {
        using var decoder = ScreenVideoDecoding.Create(isVersionTwo ? MediaCodec.ScreenVideo2 : MediaCodec.ScreenVideo);
        var header = isVersionTwo ? ScreenVideoPackets.HeaderVersionTwo(BlockSide, BlockSide, Side, Side, 0) : ScreenVideoPackets.Header(BlockSide, BlockSide, Side, Side);
        List<VideoFrame> frames = [];
        Decode(decoder, ScreenVideoDecoding.Packet([.. header, .. data], true), frames, cancellationToken);
        Decode(decoder, ScreenVideoDecoding.Packet([.. header, .. data], false), frames, cancellationToken);
        foreach (var frame in frames)
        {
            await Assert.That(frame.Width).IsEqualTo(Side);
        }
    }

    /// <summary>Expands random bytes, with and without priming bytes.</summary>
    /// <param name="primer">The random priming bytes.</param>
    /// <param name="data">The random data.</param>
    /// <param name="cancellationToken">Cancels expansion.</param>
    /// <returns>The asynchronous assertions.</returns>
    private static async Task CheckInflateAsync(byte[] primer, byte[] data, CancellationToken cancellationToken)
    {
        using var inflater = new ScreenVideoInflater();
        var output = new byte[MaximumRandomBytes];
        foreach (var candidate in new[] { primer, [] })
        {
            try
            {
                var written = inflater.Inflate(candidate, data, output, cancellationToken);
                await Assert.That(written).IsLessThanOrEqualTo(output.Length);
            }
            catch (InvalidDataException)
            {
                // Data that is not a deflate stream is refused.
            }
        }
    }

    /// <summary>Decodes a packet, allowing only the refusal of a damaged one.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packet">The packet.</param>
    /// <param name="frames">Receives the picture.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void Decode(ScreenVideoDecoder decoder, MediaPacket packet, List<VideoFrame> frames, CancellationToken cancellationToken)
    {
        try
        {
            decoder.Decode(packet, frames, cancellationToken);
        }
        catch (InvalidDataException)
        {
            // A damaged packet is refused.
        }
    }

    /// <summary>Which packet to damage, and how.</summary>
    /// <param name="Stream">The fixture number.</param>
    /// <param name="Packet">The packet number.</param>
    /// <param name="Length">A number that picks how much of the packet is kept.</param>
    /// <param name="Offset">A number that picks the byte to change.</param>
    /// <param name="Value">The bits to flip.</param>
    private readonly record struct Damage(int Stream, int Packet, int Length, int Offset, byte Value);

    /// <summary>The coded packets of a fixture's video track.</summary>
    /// <param name="Track">The track.</param>
    /// <param name="Packets">The packets' bytes.</param>
    /// <param name="Keys">Whether each packet is a key packet.</param>
    private sealed record FixtureStream(MediaTrack Track, List<byte[]> Packets, List<bool> Keys);

    /// <summary>Random priming bytes and random deflate data.</summary>
    /// <param name="Primer">The priming bytes.</param>
    /// <param name="Data">The data.</param>
    private sealed record RandomBytes(byte[] Primer, byte[] Data);
}
