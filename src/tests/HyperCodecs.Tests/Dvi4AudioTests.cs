// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks DVI4 payload packing against RFC 3551 and the IMA reconstruction intervals.</summary>
public sealed class Dvi4AudioTests
{
    /// <summary>Checks the signed predictor byte order, nibble order and state carried into the next packet.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_ConsecutivePackets_MatchesWireExamples(CancellationToken token)
    {
        const int TwoSamples = 2;
        const int InitialPredictor = 0x80;
        var first = new byte[Dvi4Audio.GetPayloadSize(TwoSamples)];
        var second = new byte[first.Length];
        var start = new Dvi4State(InitialPredictor, 0);
        var next = Dvi4Audio.Encode([0x008B, 0x0080], first, start, token);
        var end = Dvi4Audio.Encode([short.MinValue, short.MaxValue], second, next, token);
        ReadOnlySpan<byte> expectedFirst = [0x00, 0x80, 0x00, 0x00, 0x7A];
        await Assert.That(first.AsSpan().SequenceEqual(expectedFirst)).IsTrue();
        ReadOnlySpan<byte> expectedSecond = [0x00, 0x81, 0x07, 0x00, 0xF7];
        await Assert.That(second.AsSpan().SequenceEqual(expectedSecond)).IsTrue();

        var decoded = new short[TwoSamples];
        var decodedFirst = Dvi4Audio.Decode(first, decoded, token);
        ReadOnlySpan<short> expectedPcm = [0x008B, 0x0081];
        await Assert.That(decoded.AsSpan().SequenceEqual(expectedPcm)).IsTrue();
        await Assert.That(decodedFirst).IsEqualTo(next);
        var decodedSecond = Dvi4Audio.Decode(second, decoded, token);
        await Assert.That(decodedSecond).IsEqualTo(end);
    }

    /// <summary>Checks that the reserved field is ignored and both saturation endpoints obey the reconstruction rule.</summary>
    /// <param name="negative">Whether to test the negative endpoint.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_PredictorAtLimit_ClipsRatherThanWrapping(bool negative, CancellationToken token)
    {
        const int TwoSamples = 2;
        const byte ExpectedStep = 0x56;
        ReadOnlySpan<byte> high = [0x7F, 0xFE, 0x58, 0xEC, 0x00];
        ReadOnlySpan<byte> low = [0x80, 0x01, 0x58, 0xEC, 0x88];
        var samples = new short[TwoSamples];
        var state = Dvi4Audio.Decode(negative ? low : high, samples, token);
        var limit = negative ? short.MinValue : short.MaxValue;
        ReadOnlySpan<short> expected = [limit, limit];
        await Assert.That(samples.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(state).IsEqualTo(new(limit, ExpectedStep));
    }

    /// <summary>Checks generated payload sizes, retained guards and independent packet state.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The generated check.</returns>
    [Test]
    public Task Packets_GeneratedSignals_PreserveDecoderState(CancellationToken token)
    {
        const int MaximumPairs = 96;
        const int SamplesPerPair = 2;
        const int Cases = 128;
        const int LastStep = 88;
        const string Seed = "0N0XIzNsQ0O2";
        var sample = Gen.Int[short.MinValue, short.MaxValue].Select(static value => (short)value);
        var stepIndex = Gen.Int[0, LastStep].Select(static value => (byte)value);
        var states = Gen.Select(sample, stepIndex, static (predictor, index) => new Dvi4State(predictor, index));
        var signals = Gen.Int[1, MaximumPairs].SelectMany(pairs => sample.Array[pairs * SamplesPerPair]);
        var inputs = Gen.Select(signals, states, static (samples, state) => new Signal(samples, state));
        return inputs.SampleAsync(signal => VerifySignalAsync(signal, token), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Rejects malformed packets and overlapping or incomplete destination buffers before writing.</summary>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Packets_InvalidInput_LeavesOutputUntouched(CancellationToken token)
    {
        const int HeaderAndByte = 5;
        const int TwoSamples = 2;
        const byte BadStep = 89;
        const short Guard = 0x1234;
        short[] samples = [Guard, Guard];
        var packet = new byte[HeaderAndByte];
        await Assert.That(() => Dvi4Audio.Encode([0], packet, default, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Dvi4Audio.Encode([0, 0], packet.AsSpan(1), default, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Dvi4Audio.Encode([0, 0], packet, new(0, BadStep), token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Dvi4Audio.Decode([0, 0, 0], samples, token)).Throws<InvalidDataException>();
        await Assert.That(() => Dvi4Audio.Decode([0, 0, BadStep, 0, 0], samples, token)).Throws<InvalidDataException>();
        await Assert.That(() => Dvi4Audio.Decode(packet, samples.AsSpan(1), token)).Throws<ArgumentOutOfRangeException>();
        var overlapping = new short[HeaderAndByte];
        await Assert.That(() => Dvi4Audio.Encode(overlapping.AsSpan(0, TwoSamples), MemoryMarshal.AsBytes(overlapping.AsSpan()), default, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Dvi4Audio.Decode(MemoryMarshal.AsBytes(overlapping.AsSpan())[..HeaderAndByte], overlapping, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(samples[0]).IsEqualTo(Guard);
        await Assert.That(samples[1]).IsEqualTo(Guard);
    }

    /// <summary>Checks header-only and oversized counts before multiplication.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task GetSampleCount_InvalidPayloadLengths_AreRejected()
    {
        const int Header = 4;
        await Assert.That(static () => Dvi4Audio.GetSampleCount(Header)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => Dvi4Audio.GetSampleCount(int.MaxValue)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a cancelled call leaves the destination unchanged.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Packets_CancelledBeforeWriting_LeavesDestinationIntact(CancellationToken token)
    {
        const int HeaderAndByte = 5;
        const byte PacketGuard = 0xAC;
        const short SampleGuard = 0x1234;
        var packet = new byte[HeaderAndByte];
        packet[0] = PacketGuard;
        short[] samples = [SampleGuard, SampleGuard];
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        await cancelled.CancelAsync();
        await Assert.That(() => Dvi4Audio.Encode(samples, packet, default, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(packet[0]).IsEqualTo(PacketGuard);
        await Assert.That(() => Dvi4Audio.Decode(packet, samples, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(samples[0]).IsEqualTo(SampleGuard);
    }

    /// <summary>Checks that decoder state starts from the wire header and matches the encoder's final state.</summary>
    /// <param name="signal">The generated input and initial state.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task VerifySignalAsync(Signal signal, CancellationToken token)
    {
        const byte Guard = 0xAC;
        const short PcmGuard = 0x5678;
        var size = Dvi4Audio.GetPayloadSize(signal.Samples.Length);
        var packet = new byte[size + 1];
        packet[^1] = Guard;
        var encoded = Dvi4Audio.Encode(signal.Samples, packet, signal.Initial, token);
        var sampleCount = Dvi4Audio.GetSampleCount(size);
        var pcm = new short[sampleCount + 1];
        pcm[^1] = PcmGuard;
        var decoded = Dvi4Audio.Decode(packet.AsSpan(0, size), pcm, token);
        await Assert.That(decoded).IsEqualTo(encoded);
        await Assert.That(pcm[^1]).IsEqualTo(PcmGuard);
        await Assert.That(packet[^1]).IsEqualTo(Guard);
        await Assert.That(pcm[sampleCount - 1]).IsEqualTo(decoded.Predictor);
    }

    /// <summary>A generated signal and predictor for one DVI4 payload.</summary>
    /// <param name="Samples">The linear PCM input.</param>
    /// <param name="Initial">The initial state.</param>
    private readonly record struct Signal(short[] Samples, Dvi4State Initial);
}
