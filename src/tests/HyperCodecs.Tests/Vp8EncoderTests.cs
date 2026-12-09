// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;
using HyperCodecs.Video;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks the standalone VP8 writer's wire fields and reconstructed pixels.</summary>
public sealed class Vp8EncoderTests
{
    /// <summary>The VP8 keyframe start code offset.</summary>
    private const int TagLength = 3;

    /// <summary>The VP8 width's offset after the frame tag and keyframe start code.</summary>
    private const int WidthOffset = TagLength + TagLength;

    /// <summary>The VP8 height field's offset.</summary>
    private const int HeightOffset = WidthOffset + sizeof(ushort);

    /// <summary>The first bit of the partition length within the frame tag.</summary>
    private const int PartitionShift = 5;

    /// <summary>The smallest possible frame, with chroma samples rounded up to one.</summary>
    private const int MinimumDimension = 1;

    /// <summary>The largest random dimension, spanning several complete and partial macroblocks.</summary>
    private const int FuzzDimension = 37;

    /// <summary>Covers the exact frame tag, sync code, unscaled geometry, and one reconstructed pixel.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task EncodeKeyFrame_OnePixel_WritesUnscaledShownKeyFrame(CancellationToken cancellationToken)
    {
        const byte Luma = 100;
        const byte ChromaBlue = 150;
        const byte ChromaRed = 200;
        const byte UnpartitionedTag = 0x10;
        var destination = new ArrayBufferWriter<byte>();
        Vp8Encoder.EncodeKeyFrame(new([Luma], [ChromaBlue], [ChromaRed], 1, 1), destination, cancellationToken);
        var encoded = destination.WrittenMemory;
        var size = new ImageSize(1, 1);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        Vp8Decode.Decode(encoded.Span, size, output, cancellationToken);

        await Assert.That(encoded.Span[0] & ((1 << PartitionShift) - 1)).IsEqualTo((int)UnpartitionedTag);
        await Assert.That(encoded.Span.Slice(TagLength, TagLength).SequenceEqual<byte>([0x9D, 0x01, 0x2A])).IsTrue();
        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(encoded.Span[WidthOffset..])).IsEqualTo((ushort)1);
        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(encoded.Span[HeightOffset..])).IsEqualTo((ushort)1);
        await Assert.That(output.AsSpan().SequenceEqual<byte>([0xD5, 0x1F, 0x8E, 0xFF])).IsTrue();
    }

    /// <summary>Checks source validation occurs before modifying the caller's output.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task EncodeKeyFrame_IncompleteChroma_LeavesOutputUntouched(CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => Vp8Encoder.EncodeKeyFrame(new([0], [], [0], 1, 1), destination, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks cancellation has no side effects when requested on entry.</summary>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task EncodeKeyFrame_Cancelled_LeavesOutputUntouched()
    {
        var destination = new ArrayBufferWriter<byte>();
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => Vp8Encoder.EncodeKeyFrame(new([0], [0], [0], 1, 1), destination, token))
            .Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes sample values and the partially filled macroblocks created by odd dimensions.</summary>
    /// <param name="cancellationToken">Cancels the bounded sample encodes and decodes.</param>
    /// <returns>A task representing verification.</returns>
    [Test]
    public async Task EncodeKeyFrame_RandomPlanes_ReconstructWithinQuantizationError(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int Iterations = 96;
        const int MaximumSeed = 65_535;
        var destination = new ArrayBufferWriter<byte>();
        Gen.Select(
            Gen.Int[MinimumDimension, FuzzDimension],
            Gen.Int[MinimumDimension, FuzzDimension],
            Gen.Int[1, MaximumSeed],
            static (width, height, seed) => new FrameSample(width, height, seed)).Sample(sample => RoundTrip(sample, destination, cancellationToken), seed: Seed, iter: Iterations, threads: 1);
        await Assert.That(destination.WrittenCount).IsGreaterThan(Vp8KeyHeader.PrefixBytes);
    }

    /// <summary>Checks one arbitrary 4:2:0 frame against BT.601 converted reference samples.</summary>
    /// <param name="sample">The generated dimensions and sample seed.</param>
    /// <param name="destination">The reused encoded output.</param>
    /// <param name="cancellationToken">Cancels checking this frame.</param>
    /// <returns>Whether all four channels of each output pixel stay within the expected bounds.</returns>
    private static bool RoundTrip(FrameSample sample, ArrayBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var frame = new VideoFrame(sample.Width, sample.Height, 0);
        var random = new SeededRandom(sample.Seed);
        random.NextBytes(frame.Y);
        random.NextBytes(frame.U);
        random.NextBytes(frame.V);
        var planes = new LumaChromaPlanes(frame.Y, frame.U, frame.V, sample.Width, sample.Height);
        destination.ResetWrittenCount();
        Vp8Encoder.EncodeKeyFrame(planes, destination, cancellationToken);

        var size = new ImageSize(sample.Width, sample.Height);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        LumaChromaConverter.ToBlueGreenRedAlpha(planes, ColorMatrix.Bt601Limited, expected);
        Vp8Decode.Decode(destination.WrittenSpan, size, actual, cancellationToken);
        return WithinQuantization(expected, actual);
    }

    /// <summary>Compares the reconstructed RGBA pixels to equivalent input converted as BGRA.</summary>
    /// <param name="expected">The BGRA conversion of the original samples.</param>
    /// <param name="actual">The RGBA reconstruction.</param>
    /// <returns>Whether every channel meets the fixed quantization error bound.</returns>
    private static bool WithinQuantization(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        const int Blue = 2;
        const int Alpha = 3;
        const int Tolerance = 12;
        for (var index = 0; index < actual.Length; index += sizeof(int))
        {
            if (Math.Abs(actual[index] - expected[index + Blue]) > Tolerance
                || Math.Abs(actual[index + 1] - expected[index + 1]) > Tolerance
                || Math.Abs(actual[index + Blue] - expected[index]) > Tolerance
                || actual[index + Alpha] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated planar picture.</summary>
    /// <param name="Width">The visible width.</param>
    /// <param name="Height">The visible height.</param>
    /// <param name="Seed">The sample generator seed.</param>
    private readonly record struct FrameSample(int Width, int Height, int Seed);
}
