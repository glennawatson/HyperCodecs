// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks G.711 decision intervals and WAVE framing against the standard's code words.</summary>
public sealed class G711EncoderTests
{
    /// <summary>The nominal telephony sample rate specified by ITU-T G.711 section 2.</summary>
    private const int SampleRate = 8_000;

    /// <summary>The data and fact chunk headers' lengths.</summary>
    private const int ChunkHeader = 8;

    /// <summary>The number of samples spanning both signs and the signed PCM16 endpoints.</summary>
    private const int PcmRange = ushort.MaxValue + 1;

    /// <summary>Gets the positive A-law segment endpoints of Table 1a, in signed PCM16 units.</summary>
    private static ReadOnlySpan<ushort> ALawEndpoints => [0x0100, 0x0200, 0x0400, 0x0800, 0x1000, 0x2000, 0x4000, 0x8000];

    /// <summary>Gets the positive mu-law segment endpoints of Table 2a, in signed PCM16 units.</summary>
    private static ReadOnlySpan<ushort> MuLawEndpoints => [0x007C, 0x017C, 0x037C, 0x077C, 0x0F7C, 0x1F7C, 0x3F7C, 0x7F7C];

    /// <summary>Matches A-law's first two constant-width segments, sign and even-bit inversion.</summary>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_ALaw_RespectsTableOneBoundaries(CancellationToken token)
    {
        ReadOnlySpan<short> samples = [short.MinValue, -0x0101, -0x0100, -0x0011, -0x0010, -1, 0, 0x000F, 0x0010, 0x00FF, 0x0100, 0x01FF, 0x0200, short.MaxValue];
        ReadOnlySpan<byte> expected = [0x2A, 0x45, 0x5A, 0x54, 0x55, 0x55, 0xD5, 0xD5, 0xD4, 0xDA, 0xC5, 0xCA, 0xF5, 0xAA];
        var output = new byte[samples.Length];
        G711Encoder.Encode(samples, output, G711Law.ALaw, token);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Matches mu-law's signed zero, first segment transitions and saturation.</summary>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_MuLaw_RespectsTableTwoBoundaries(CancellationToken token)
    {
        ReadOnlySpan<short> samples = [short.MinValue, -0x007D, -0x007C, -0x0005, -0x0004, -1, 0, 0x0003, 0x0004, 0x007B, 0x007C, 0x017B, 0x017C, short.MaxValue];
        ReadOnlySpan<byte> expected = [0x00, 0x6F, 0x70, 0x7E, 0x7F, 0x7F, 0xFF, 0xFF, 0xFE, 0xF0, 0xEF, 0xE0, 0xDF, 0x80];
        var output = new byte[samples.Length];
        G711Encoder.Encode(samples, output, G711Law.MuLaw, token);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks every possible linear input against the table's explicit interval endpoints.</summary>
    /// <param name="law">The table to check.</param>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(G711Law.ALaw)]
    [Arguments(G711Law.MuLaw)]
    public async Task Encode_EveryPcm16Value_MatchesDecisionIntervals(G711Law law, CancellationToken token)
    {
        var samples = new short[PcmRange + 1];
        for (var index = 0; index < PcmRange; index++)
        {
            samples[index] = (short)(short.MinValue + index);
        }

        // An extra sample exercises the scalar tail after the first bounded sample block.
        samples[^1] = short.MinValue;
        await Assert.That(MatchesIntervals(samples, law, token)).IsTrue();
    }

    /// <summary>Fuzzes lengths, signed samples and both code mappings against the decision intervals.</summary>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>The generated check.</returns>
    [Test]
    public async Task Encode_GeneratedSamples_MatchesDecisionIntervals(CancellationToken token)
    {
        const int LargestBlock = 175;
        const int Cases = 196;
        const string Seed = "0N0XIzNsQ0O2";
        var sample = Gen.Int[short.MinValue, short.MaxValue].Select(static value => (short)value);
        var frames = Gen.Int[0, LargestBlock].SelectMany(length => sample.Array[length]);
        await frames.SampleAsync(
            async samples =>
            {
                await Assert.That(MatchesIntervals(samples, G711Law.ALaw, token)).IsTrue();
                await Assert.That(MatchesIntervals(samples, G711Law.MuLaw, token)).IsTrue();
            },
            seed: Seed,
            iter: Cases,
            threads: 1);
    }

    /// <summary>Writes a companded WAVE with the matching format tag, frame count and RIFF alignment.</summary>
    /// <param name="law">The companding law.</param>
    /// <param name="codec">The reported decoder codec.</param>
    /// <param name="token">Cancels encoding or validation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(G711Law.ALaw, MediaCodec.ALaw)]
    [Arguments(G711Law.MuLaw, MediaCodec.MuLaw)]
    public async Task EncodeG711_OddMonoPayload_WritesCompandedWave(G711Law law, MediaCodec codec, CancellationToken token)
    {
        short[] samples = [short.MinValue, -0x0010, -1, 0, 0x0010, 0x0200, short.MaxValue];
        var output = new ArrayBufferWriter<byte>();
        WaveEncoder.EncodeG711(samples, SampleRate, 1, law, output, token);
        var fact = output.WrittenSpan.IndexOf("fact"u8);
        var data = output.WrittenSpan.IndexOf("data"u8);

        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(output.WrittenSpan[(fact + ChunkHeader)..])).IsEqualTo(samples.Length);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(output.WrittenSpan[(data + sizeof(uint))..])).IsEqualTo(samples.Length);
        await Assert.That(output.WrittenCount - data - ChunkHeader).IsEqualTo(samples.Length + 1);
        await Assert.That(output.WrittenSpan[^1]).IsEqualTo((byte)0);

        await using var stream = new MemoryStream(output.WrittenSpan.ToArray());
        using var reader = Required.Value(MediaContainers.Open(stream));
        await Assert.That(reader.Tracks[0].Codec).IsEqualTo(codec);
        var packet = new MediaPacket();
        await Assert.That(reader.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(Reference(samples, law))).IsTrue();
        await Assert.That(reader.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks that invalid buffers, law and frame sizes fail without writing bytes.</summary>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_InvalidInput_LeavesOutputUntouched(CancellationToken token)
    {
        const int Channels = 2;
        const byte Sentinel = 0xA5;
        byte[] destination = [Sentinel];
        await Assert.That(() => G711Encoder.Encode([0, 1], destination, G711Law.ALaw, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => G711Encoder.Encode([0], destination, (G711Law)(-1), token)).Throws<ArgumentOutOfRangeException>();
        short[] overlapping = [0];
        await Assert.That(() => G711Encoder.Encode(overlapping, MemoryMarshal.AsBytes(overlapping.AsSpan()), G711Law.ALaw, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination[0]).IsEqualTo(Sentinel);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => WaveEncoder.EncodeG711([0], SampleRate, Channels, G711Law.ALaw, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that pre-cancelled conversions do not change the destination or emit a WAVE header.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_CancelledBeforeWriting_LeavesOutputUntouched(CancellationToken token)
    {
        const byte Sentinel = 0xA5;
        byte[] destination = [Sentinel];
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        await cancelled.CancelAsync();
        await Assert.That(() => G711Encoder.Encode([0], destination, G711Law.MuLaw, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(destination[0]).IsEqualTo(Sentinel);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => WaveEncoder.EncodeG711([0], SampleRate, 1, G711Law.MuLaw, writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares one encoded block with independent segment searches, leaving a guard byte after the written samples.</summary>
    /// <param name="samples">The signed linear PCM.</param>
    /// <param name="law">The companding table.</param>
    /// <param name="token">Cancels the conversion.</param>
    /// <returns>Whether the written bytes and the trailing guard are correct.</returns>
    private static bool MatchesIntervals(ReadOnlySpan<short> samples, G711Law law, CancellationToken token)
    {
        const byte Guard = 0xA5;
        var encoded = new byte[samples.Length + 1];
        encoded[^1] = Guard;
        G711Encoder.Encode(samples, encoded, law, token);
        return encoded[^1] == Guard && encoded.AsSpan(0, samples.Length).SequenceEqual(Reference(samples, law));
    }

    /// <summary>Derives the expected code words from segment interval widths rather than bit normalization.</summary>
    /// <param name="samples">The signed samples.</param>
    /// <param name="law">The companding table.</param>
    /// <returns>The expected code words.</returns>
    private static byte[] Reference(ReadOnlySpan<short> samples, G711Law law)
    {
        var useALaw = law == G711Law.ALaw;
        var endpoints = useALaw ? ALawEndpoints : MuLawEndpoints;
        var expected = new byte[samples.Length];
        for (var index = 0; index < samples.Length; index++)
        {
            var input = samples[index];
            var interval = DecisionInterval(input < 0 ? -input - 1 : input, endpoints, useALaw);
            expected[index] = useALaw ? (byte)(interval ^ (input < 0 ? 0x55 : 0xD5)) : (byte)((input < 0 ? 0x7F : 0xFF) - interval);
        }

        return expected;
    }

    /// <summary>Finds the table interval containing one nonnegative uniform input.</summary>
    /// <param name="magnitude">The input in PCM16 units.</param>
    /// <param name="endpoints">Segment endpoints for the active law.</param>
    /// <param name="useALaw">Whether the table has a full-width first interval.</param>
    /// <returns>The interval number, saturating at the highest one.</returns>
    private static int DecisionInterval(int magnitude, ReadOnlySpan<ushort> endpoints, bool useALaw)
    {
        const int IntervalsPerSegment = 16;
        const int MuLawFirstInterval = 4;
        const int MuLawFirstStep = 8;
        var segment = 0;
        var start = 0;
        while (segment < endpoints.Length && magnitude >= endpoints[segment])
        {
            start = endpoints[segment];
            segment++;
        }

        if (segment == endpoints.Length)
        {
            return (endpoints.Length * IntervalsPerSegment) - 1;
        }

        if (!useALaw && segment == 0)
        {
            return (magnitude + MuLawFirstInterval) / MuLawFirstStep;
        }

        var step = (endpoints[segment] - start) / IntervalsPerSegment;
        return (segment * IntervalsPerSegment) + ((magnitude - start) / step);
    }
}
