// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Flac;

namespace HyperCodecs.Tests;

/// <summary>Checks the native FLAC writer against the normal container and decoder entry points.</summary>
public sealed class FlacEncoderTests
{
    /// <summary>The conventional rate for these fixtures.</summary>
    private const int Rate = 44_100;

    /// <summary>A signed 16-bit input.</summary>
    private const int SixteenBits = 16;

    /// <summary>The bits of a full-width sample.</summary>
    private const int ThirtyTwoBits = 32;

    /// <summary>The bits the noise is shifted down so that it is loud but not full scale.</summary>
    private const int NoiseShift = 11;

    /// <summary>Where the spike is.</summary>
    private const int SpikeAt = 100;

    /// <summary>The seed of the noise.</summary>
    private const int NoiseSeed = 7;

    /// <summary>The bytes of noise.</summary>
    private const int NoiseBytes = 4 * 2000;

    /// <summary>The frames of the straight line.</summary>
    private const int RampFrames = 300;

    /// <summary>How much the straight line rises each frame.</summary>
    private const int RampStep = 3;

    /// <summary>The writer's preferred frame size.</summary>
    private const int FrameSize = 4096;

    /// <summary>The frames of the shaped sound: two blocks and a few more.</summary>
    private const int ShapedFrames = (FrameSize * 2) + 5;

    /// <summary>The channels of the shaped sound.</summary>
    private const int StereoChannels = 2;

    /// <summary>The number of generated interleaved inputs.</summary>
    private const int Cases = 96;

    /// <summary>The repeatable seed of the property run.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Preserves correlated PCM across frame boundaries, including the partial final frame.</summary>
    /// <param name="rate">The requested sample rate.</param>
    /// <param name="channels">The number of interleaved channels.</param>
    /// <param name="depth">The number of bits in an input sample.</param>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(44_100, 1, 16)]
    [Arguments(48_000, 2, 24)]
    [Arguments(77_000, 3, 24)]
    [Arguments(100_030, 6, 20)]
    [Arguments(705_601, 8, 31)]
    [Arguments(192_000, 2, 32)]
    public Task Encode_CorrelatedPcm_RoundTrips(int rate, int channels, int depth, CancellationToken cancellationToken) =>
        CheckRoundTripAsync(FlacEncoderInput.Tone(FrameSize + 1, channels, depth), rate, channels, depth, cancellationToken);

    /// <summary>Round trips stereo sound of each shape over several blocks and a short last one.</summary>
    /// <param name="shape">The shape of the sound.</param>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(EncoderSignal.Silence)]
    [Arguments(EncoderSignal.Constant)]
    [Arguments(EncoderSignal.WastedBits)]
    [Arguments(EncoderSignal.IdenticalChannels)]
    [Arguments(EncoderSignal.OppositeChannels)]
    [Arguments(EncoderSignal.RightSilent)]
    [Arguments(EncoderSignal.LeftSilent)]
    [Arguments(EncoderSignal.FullScaleSquare)]
    public Task Encode_SignalShape_RoundTrips(EncoderSignal shape, CancellationToken cancellationToken) =>
        CheckRoundTripAsync(FlacEncoderInput.Shaped(shape, ShapedFrames), Rate, StereoChannels, SixteenBits, cancellationToken);

    /// <summary>Round trips short inputs, whose only block is smaller than the nominal block size, and sample rates that are coded in different ways.</summary>
    /// <param name="frames">The samples per channel.</param>
    /// <param name="rate">The sample rate.</param>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1, 8_000)]
    [Arguments(2, 22_000)]
    [Arguments(5, 100_000)]
    [Arguments(17, 100_010)]
    [Arguments(300, 100_001)]
    [Arguments(300, 176_400)]
    [Arguments(4_097, 192_000)]
    public Task Encode_ShortInputAndRate_RoundTrips(int frames, int rate, CancellationToken cancellationToken) =>
        CheckRoundTripAsync(FlacEncoderInput.Tone(frames, 1, SixteenBits), rate, 1, SixteenBits, cancellationToken);

    /// <summary>Encodes full-scale noise, which needs the widest Rice parameters and long runs of leading zero bits.</summary>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_FullScaleNoise_RoundTrips(CancellationToken cancellationToken) =>
        CheckRoundTripAsync(MemoryMarshal.Cast<byte, int>(RandomData.Bytes(NoiseSeed, NoiseBytes)).ToArray(), Rate, 1, ThirtyTwoBits, cancellationToken);

    /// <summary>Encodes loud noise with one full-scale spike, which makes the encoder use wide Rice parameters and a spike far longer than a word of leading zero bits.</summary>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_NoiseWithASpike_RoundTrips(CancellationToken cancellationToken)
    {
        var noise = MemoryMarshal.Cast<byte, int>(RandomData.Bytes(NoiseSeed, NoiseBytes)).ToArray();
        for (var index = 0; index < noise.Length; index++)
        {
            noise[index] >>= NoiseShift;
        }

        noise[SpikeAt] = int.MaxValue;
        return CheckRoundTripAsync(noise, Rate, 1, ThirtyTwoBits, cancellationToken);
    }

    /// <summary>Encodes a straight line, which a fixed predictor matches exactly so the residual is all zero.</summary>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_StraightLine_RoundTrips(CancellationToken cancellationToken)
    {
        var line = new int[RampFrames * StereoChannels];
        for (var index = 0; index < line.Length; index++)
        {
            line[index] = index / StereoChannels * RampStep;
        }

        return CheckRoundTripAsync(line, Rate, StereoChannels, SixteenBits, cancellationToken);
    }

    /// <summary>Fuzzes legal depths, channel counts, input sizes and sample extrema.</summary>
    /// <param name="cancellationToken">Cancels the property run.</param>
    /// <returns>The pending property test.</returns>
    [Test]
    public Task Encode_GeneratedInterleavedPcm_RoundTrips(CancellationToken cancellationToken)
    {
        const int MinimumDepth = 4;
        const int MaximumDepth = 32;
        const int MaximumChannels = 8;
        const int MaximumFrames = 320;
        return Gen.Select(
            Gen.Int[1, MaximumFrames],
            Gen.Int[1, MaximumChannels],
            Gen.Int[MinimumDepth, MaximumDepth],
            Gen.Int,
            static (frames, channels, depth, seed) => new GeneratedPcm(channels, depth, FlacEncoderInput.Noise(frames, channels, depth, seed)))
            .SampleAsync(input => CheckRoundTripAsync(input.Samples, Rate, input.Channels, input.Depth, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks the special STREAMINFO and frame lengths for one sample.</summary>
    /// <param name="cancellationToken">Cancels encoding and verification.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_SingleConstantSample_RoundTrips(CancellationToken cancellationToken) =>
        CheckRoundTripAsync([short.MinValue], Rate, 1, SixteenBits, cancellationToken);

    /// <summary>Rejects a bad sample after the first frame without publishing any file data.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_OutOfRangeSample_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        var input = new int[FrameSize + 1];
        input[^1] = short.MaxValue + 1;
        await Assert.That(() => FlacEncoder.Encode(input, Rate, 1, SixteenBits, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects a partial interleaved frame before advancing the output.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_PartialInterleavedFrame_LeavesWriterUntouched(CancellationToken cancellationToken)
    {
        const int Stereo = 2;
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => FlacEncoder.Encode([0], Rate, Stereo, SixteenBits, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Observes cancellation before publishing any stream data.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_Canceled_LeavesWriterUntouched()
    {
        var destination = new ArrayBufferWriter<byte>();
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => FlacEncoder.Encode([0], Rate, 1, SixteenBits, destination, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks UTF-8-style frame numbering at changes in prefix width.</summary>
    /// <param name="number">The numeric frame index.</param>
    /// <param name="bytes">Its required hexadecimal bytes.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x7FU, "7F")]
    [Arguments(0x80U, "C280")]
    [Arguments(0x7FFU, "DFBF")]
    [Arguments(0x800U, "E0A080")]
    [Arguments(0xFFFFU, "EFBFBF")]
    [Arguments(0x10000U, "F0908080")]
    [Arguments(0x7FFFFFFFU, "FDBFBFBFBFBF")]
    public async Task WriteNumber_CodeWidthBoundaries_MatchWireBytes(uint number, string bytes)
    {
        Span<byte> output = stackalloc byte[FlacFrameHeader.MaximumLength];
        var length = FlacWriteHeaders.WriteNumber(output, number);
        await Assert.That(output[..length].SequenceEqual(Convert.FromHexString(bytes))).IsTrue();
    }

    /// <summary>Writes full-width samples only when they start on a byte boundary.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task WriteBigEndianWords_UnalignedPrefix_DoesNotPad()
    {
        const int Nibble = 4;
        const int ByteWidth = 8;
        const int BufferSize = 10;
        const int Sample = 0x12345678;
        Span<byte> output = stackalloc byte[BufferSize];
        var writer = new MostSignificantBitWriter(output);
        writer.Write(0xA, Nibble);
        var unaligned = writer.TryWriteBigEndianWords([Sample]);
        writer.Write(0xB, Nibble);
        var aligned = writer.TryWriteBigEndianWords([Sample, -1]);
        writer.Write(0xCD, ByteWidth);
        var length = writer.Complete();
        var matches = output[..length].SequenceEqual(Convert.FromHexString("AB12345678FFFFFFFFCD"));
        await Assert.That(unaligned).IsFalse();
        await Assert.That(aligned).IsTrue();
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Encodes a stream, checks its format and compares every decoded sample.</summary>
    /// <param name="samples">The exact signed PCM input.</param>
    /// <param name="rate">The sample rate.</param>
    /// <param name="channels">The interleaved channel count.</param>
    /// <param name="depth">The bit depth of the input.</param>
    /// <param name="cancellationToken">Cancels encoding and packet traversal.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task CheckRoundTripAsync(int[] samples, int rate, int channels, int depth, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        FlacEncoder.Encode(samples, rate, channels, depth, destination, cancellationToken);
        using var container = Open(destination);
        var track = container.Tracks[0];
        await Assert.That(track.SampleRate).IsEqualTo(rate);
        await Assert.That(track.Channels).IsEqualTo(channels);
        await Assert.That(track.BitsPerSample).IsEqualTo(depth);
        var decoded = Decode(container, track, cancellationToken);
        await Assert.That(decoded.Count).IsEqualTo(samples.Length);

        var scale = MathF.ScaleB(1, 1 - depth);
        for (var index = 0; index < samples.Length; index++)
        {
            var expected = BitConverter.SingleToInt32Bits(samples[index] * scale);
            var actual = BitConverter.SingleToInt32Bits(decoded.Samples[index]);
            if (actual != expected)
            {
                await Assert.That(actual).IsEqualTo(expected);
            }
        }
    }

    /// <summary>Opens the generated bytes as a native FLAC file.</summary>
    /// <param name="destination">The buffer containing the file.</param>
    /// <returns>The open container.</returns>
    /// <exception cref="InvalidDataException">The encoded stream did not open.</exception>
    private static MediaContainer Open(ArrayBufferWriter<byte> destination)
    {
        var stream = new MemoryStream(destination.WrittenSpan.ToArray(), writable: false);
        var container = MediaContainers.Open(stream);
        if (container is null)
        {
            stream.Dispose();
            throw new InvalidDataException("The generated FLAC did not open.");
        }

        return container;
    }

    /// <summary>Decodes every packet into reusable PCM storage.</summary>
    /// <param name="container">The generated native FLAC stream.</param>
    /// <param name="track">The stream's only audio track.</param>
    /// <param name="cancellationToken">Cancels the packet loop.</param>
    /// <returns>The normalized PCM.</returns>
    /// <exception cref="InvalidDataException">The encoder wrote a format the decoder cannot open.</exception>
    private static PcmBuffer Decode(MediaContainer container, MediaTrack track, CancellationToken cancellationToken)
    {
        using var decoder = AudioDecoders.Create(track) ?? throw new InvalidDataException("The generated track had no decoder.");
        var output = new PcmBuffer();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            cancellationToken.ThrowIfCancellationRequested();
            decoder.Decode(packet, output);
        }

        return output;
    }

    /// <summary>One generated input with its declared FLAC format.</summary>
    /// <param name="Channels">The number of interleaved channels.</param>
    /// <param name="Depth">The signed sample depth.</param>
    /// <param name="Samples">The exact input values.</param>
    private sealed record GeneratedPcm(int Channels, int Depth, int[] Samples);
}
