// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using CsCheck;
using HyperCodecs.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks WAVE headers, PCM conversion and non-seekable writing.</summary>
public sealed class WaveEncoderTests
{
    /// <summary>The test sampling rate.</summary>
    private const int Rate = 8_000;

    /// <summary>The size of a RIFF chunk header.</summary>
    private const int ChunkHeader = 8;

    /// <summary>The start of a fmt body with no preceding chunks.</summary>
    private const int FormatAt = 20;

    /// <summary>The bytes in the standard PCM file prefix.</summary>
    private const int PcmHeader = 44;

    /// <summary>Matches a hand-written RIFF PCM file including an odd-payload pad byte.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_OddPcm8_MatchesRiffBytes(CancellationToken token)
    {
        byte[] expected =
        [
            0x52, 0x49, 0x46, 0x46, 0x28, 0, 0, 0, 0x57, 0x41, 0x56, 0x45,
            0x66, 0x6D, 0x74, 0x20, 0x10, 0, 0, 0, 1, 0, 1, 0,
            0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 0x08, 0,
            0x64, 0x61, 0x74, 0x61, 0x03, 0, 0, 0, 0, 0x80, 0xFF, 0,
        ];
        var output = new ArrayBufferWriter<byte>();
        WaveEncoder.Encode([0, 0x80, 0xFF], new(Rate, 1, WaveSampleFormat.Pcm8), output, token);
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks fact counts, padding and data bytes across all sample formats.</summary>
    /// <param name="sampleFormat">The input sample representation.</param>
    /// <param name="width">Bytes per single-channel sample.</param>
    /// <param name="codec">The codec that the reader should report.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(WaveSampleFormat.Pcm8, 1, MediaCodec.Pcm)]
    [Arguments(WaveSampleFormat.Pcm16, 2, MediaCodec.Pcm)]
    [Arguments(WaveSampleFormat.Pcm24, 3, MediaCodec.Pcm)]
    [Arguments(WaveSampleFormat.Pcm32, 4, MediaCodec.Pcm)]
    [Arguments(WaveSampleFormat.Float32, 4, MediaCodec.PcmFloat)]
    [Arguments(WaveSampleFormat.Float64, 8, MediaCodec.PcmFloat)]
    [Arguments(WaveSampleFormat.ALaw, 1, MediaCodec.ALaw)]
    [Arguments(WaveSampleFormat.MuLaw, 1, MediaCodec.MuLaw)]
    public async Task Encode_Formats_KeepExactPackedSamples(WaveSampleFormat sampleFormat, int width, MediaCodec codec, CancellationToken token)
    {
        const int Frames = 3;
        const int ByteBits = 8;
        var input = new byte[Frames * width];
        input.AsSpan().Fill(0x91);
        var output = new ArrayBufferWriter<byte>();
        WaveEncoder.Encode(input, new(Rate, 1, sampleFormat), output, token);
        var file = output.WrittenMemory.ToArray();
        var facts = output.WrittenSpan.IndexOf("fact"u8);
        var data = output.WrittenSpan.IndexOf("data"u8);
        await Assert.That(facts >= 0).IsEqualTo(codec != MediaCodec.Pcm);
        if (facts >= 0)
        {
            await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(facts + ChunkHeader))).IsEqualTo(Frames);
        }

        await Assert.That(file.Length - data - ChunkHeader).IsEqualTo(input.Length + (input.Length & 1));
        await using var stream = new MemoryStream(file);
        using var wave = Required.Value(MediaContainers.Open(stream));
        var packet = new MediaPacket();
        await Assert.That(wave.Tracks[0].Codec).IsEqualTo(codec);
        await Assert.That(wave.Tracks[0].BitsPerSample).IsEqualTo(width * ByteBits);
        await Assert.That(wave.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Data.SequenceEqual(input)).IsTrue();
        await Assert.That(wave.ReadPacket(packet)).IsFalse();
    }

    /// <summary>Checks the extensible format's channel mask, quantization depth and PCM subtype.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_SurroundPcm24_WritesExtensibleFormat(CancellationToken token)
    {
        const int Surround = 6;
        const uint Speakers = 0x3F;
        const int Bytes24 = 3;
        var output = new ArrayBufferWriter<byte>();
        WaveEncoder.Encode(new byte[Surround * Bytes24], new(Rate, Surround, WaveSampleFormat.Pcm24, Speakers), output, token);
        ReadOnlySpan<byte> expected =
        [
            0xFE, 0xFF, 0x06, 0, 0x40, 0x1F, 0, 0, 0x80, 0x32, 0x02, 0, 0x12, 0, 0x18, 0,
            0x16, 0, 0x18, 0, 0x3F, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0x10, 0, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71,
        ];
        await Assert.That(output.WrittenSpan.Slice(FormatAt, expected.Length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Does not treat a different subtype UUID with the same leading bytes as PCM.</summary>
    /// <param name="token">Cancels writing the test header.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Open_ExtensibleUnknownUuid_ReturnsNull(CancellationToken token)
    {
        const int GuidSuffixAt = 46;
        const int Bytes24 = 3;
        var output = new ArrayBufferWriter<byte>();
        WaveEncoder.Encode(new byte[Bytes24], new(Rate, 1, WaveSampleFormat.Pcm24), output, token);
        var file = output.WrittenSpan.ToArray();
        file[GuidSuffixAt] = 1;
        await using var stream = new MemoryStream(file);
        using var wave = MediaContainers.Open(stream);
        await Assert.That(wave).IsNull();
    }

    /// <summary>Compares clipping, ties, NaN and tail handling with independent double-precision arithmetic.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The generated check.</returns>
    [Test]
    public Task EncodePcm16_FuzzedSamples_EqualReference(CancellationToken token)
    {
        const int MaximumSize = 75;
        const int Cases = 160;
        const float Half = 0.5F;
        const float Range = 32_768F;
        const string Seed = "0N0XIzNsQ0O2";
        var arbitrary = Gen.Int.Select(BitConverter.Int32BitsToSingle);
        var nearHalf = Gen.Int[short.MinValue, short.MaxValue].Select(static value => (value + Half) / Range);
        var inputs = Gen.Int[1, MaximumSize].SelectMany(size => Gen.OneOf(arbitrary, nearHalf).Array[size]);
        return inputs.SampleAsync(samples => VerifyPcm16Async(samples, token), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Quantizes nonfinite inputs and the full positive and negative range in vector and scalar positions.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public Task EncodePcm16_NaNsAndInfinities_ClipOrSilence(CancellationToken token) =>
        VerifyPcm16Async([float.NaN, float.PositiveInfinity, float.NegativeInfinity, -0F, 1F, -1F, 0F, float.NaN, float.PositiveInfinity, float.NaN], token);

    /// <summary>Confirms that the stream path copies exactly the declared payload and leaves both streams open.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task EncodeStream_OddFrames_LeavesInputAtNextByte(CancellationToken token)
    {
        const int Frames = 3;
        byte[] samples = [0x80, 0, 0xFF, 0x23];
        await using var packedInput = new MemoryStream();
        await using (var pack = new DeflateStream(packedInput, CompressionMode.Compress, true))
        {
            await pack.WriteAsync(samples, token);
        }

        packedInput.Position = 0;
        await using var source = new DeflateStream(packedInput, CompressionMode.Decompress, true);
        await using var packedOutput = new MemoryStream();
        await using (var destination = new DeflateStream(packedOutput, CompressionMode.Compress, true))
        {
            WaveEncoder.Encode(source, Frames, new(Rate, 1, WaveSampleFormat.Pcm8), destination, token);
        }

        await Assert.That(source.ReadByte()).IsEqualTo((int)samples[^1]);
        packedOutput.Position = 0;
        await using var unpacked = new DeflateStream(packedOutput, CompressionMode.Decompress);
        var file = new byte[PcmHeader + Frames + 1];
        await unpacked.ReadExactlyAsync(file, token);
        await Assert.That(file.AsSpan(PcmHeader, Frames).SequenceEqual(samples.AsSpan(0, Frames))).IsTrue();
        await Assert.That(file[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Rejects invalid framing, channel masks and cancelled calls before appending a header.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_InvalidInput_DoesNotWrite(CancellationToken token)
    {
        const int Stereo = 2;
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => WaveEncoder.Encode([1], new(Rate, Stereo, WaveSampleFormat.Pcm16), output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => WaveEncoder.Encode([], new(Rate, Stereo, WaveSampleFormat.Float32, 1), output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => WaveEncoder.Encode([], new(Rate, 1, (WaveSampleFormat)(-1)), output, token)).Throws<ArgumentOutOfRangeException>();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        await cancelled.CancelAsync();
        await Assert.That(() => WaveEncoder.EncodePcm16([], Rate, 1, output, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Writes a valid empty WAVE without consuming anything from the source.</summary>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task EncodeStream_ZeroFrames_WritesOnlyTheHeader(CancellationToken token)
    {
        await using var source = new MemoryStream([0x80]);
        await using var output = new MemoryStream();
        WaveEncoder.Encode(source, 0, new(Rate, 1, WaveSampleFormat.Pcm8), output, token);
        await Assert.That(source.Position).IsEqualTo(0);
        await Assert.That(output.Length).IsEqualTo((long)PcmHeader);
        output.Position = 0;
        using var wave = Required.Value(MediaContainers.Open(output));
        await Assert.That(wave.ReadPacket(new())).IsFalse();
    }

    /// <summary>Compares every encoded PCM16 word with the independently rounded sample.</summary>
    /// <param name="samples">The raw float input.</param>
    /// <param name="token">Cancels writing.</param>
    /// <returns>The pending assertion.</returns>
    private static async Task VerifyPcm16Async(float[] samples, CancellationToken token)
    {
        const double Range = 32_768D;
        var output = new ArrayBufferWriter<byte>();
        WaveEncoder.EncodePcm16(samples, Rate, 1, output, token);
        var expected = new byte[samples.Length * sizeof(short)];
        for (var at = 0; at < samples.Length; at++)
        {
            var sample = float.IsNaN(samples[at]) ? 0 : Math.Round(samples[at] * Range, MidpointRounding.ToEven);
            BinaryPrimitives.WriteInt16LittleEndian(expected.AsSpan(at * sizeof(short)), (short)Math.Clamp(sample, short.MinValue, short.MaxValue));
        }

        await Assert.That(output.WrittenSpan[PcmHeader..].SequenceEqual(expected)).IsTrue();
    }
}
