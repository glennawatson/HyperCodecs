// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.OpenExr;

namespace HyperCodecs.Tests;

/// <summary>Checks OpenEXR stream layout and byte and HDR sample preservation.</summary>
public sealed class OpenExrEncoderTests
{
    /// <summary>The width of the exact scanline example.</summary>
    private const int ExampleWidth = 2;

    /// <summary>The largest generated width, including complete SIMD blocks and scalar tails.</summary>
    private const int MaximumWidth = 41;

    /// <summary>The largest generated height.</summary>
    private const int MaximumHeight = 19;

    /// <summary>The number of generated cases per property.</summary>
    private const int FuzzCases = 96;

    /// <summary>The reproducible seed for the generated cases.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Gets the known row, including signed and above-unit colour samples.</summary>
    private static ReadOnlySpan<uint> ExampleBits => [0x40000000, 0xC0000000, 0x3E800000, 0x3F800000, 0xBF800000, 0x00000000, 0x40800000, 0x3F000000];

    /// <summary>Gets the known row as FLOAT samples.</summary>
    private static ReadOnlySpan<float> ExamplePixels => MemoryMarshal.Cast<uint, float>(ExampleBits);

    /// <summary>Gets a vector and tail containing signed zero, infinities, subnormals and NaNs.</summary>
    private static ReadOnlySpan<uint> SpecialBits =>
    [
        0x7FC60201, 0x80000000, 0x7F800000, 0x00000001,
        0xFF800000, 0xFFC00001, 0x3F800000, 0x00000000,
        0x00000000, 0x80000001, 0x3F000000, 0x3F800000,
        0x7FC00002, 0x7F800000, 0xFF800000, 0x3F800000,
        0x7FC00003, 0x80000000, 0x7F800000, 0x3F800000,
    ];

    /// <summary>Gets the row header followed by little-endian A, B, G and R planes.</summary>
    private static ReadOnlySpan<byte> ExampleChunk =>
    [
        0x00, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x3F,
        0x00, 0x00, 0x80, 0x3E, 0x00, 0x00, 0x80, 0x40,
        0x00, 0x00, 0x00, 0xC0, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x80, 0xBF,
    ];

    /// <summary>Checks the standard magic, file-relative chunk offset and ordered FLOAT byte planes.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_AppendedScanline_WritesRelativeOffsetAndExactChunk(CancellationToken cancellationToken)
    {
        const uint ExpectedMagic = 20_000_630;
        const uint ExpectedVersion = 2;
        var size = new ImageSize(ExampleWidth, 1);
        var destination = new ArrayBufferWriter<byte>();
        destination.Write([byte.MaxValue]);
        OpenExrImages.Encode(ExamplePixels, size, destination, cancellationToken);

        var encoded = destination.WrittenMemory[1..];
        var header = OpenExrHeader.Read(encoded.Span, cancellationToken);
        var firstChunk = BinaryPrimitives.ReadInt64LittleEndian(encoded.Span[header.OffsetTable..]);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(encoded.Span)).IsEqualTo(ExpectedMagic);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(encoded.Span[sizeof(uint)..])).IsEqualTo(ExpectedVersion);
        await Assert.That(header.Size).IsEqualTo(size);
        await Assert.That(header.Compression).IsEqualTo(OpenExrCompression.None);
        await Assert.That(firstChunk).IsEqualTo((long)header.OffsetTable + sizeof(ulong));
        await Assert.That(encoded.Span[(int)firstChunk..].SequenceEqual(ExampleChunk)).IsTrue();
    }

    /// <summary>Checks bit preservation in both the vector block and its scalar tail.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_SpecialFloatSamples_PreservesExactBits(CancellationToken cancellationToken)
    {
        var size = new ImageSize(SpecialBits.Length / ImageSize.PixelBytes, 1);
        var destination = new ArrayBufferWriter<byte>();
        OpenExrImages.Encode(MemoryMarshal.Cast<uint, float>(SpecialBits), size, destination, cancellationToken);
        var output = new float[SpecialBits.Length];
        var actual = OpenExrImages.Decode(destination.WrittenMemory, output, cancellationToken);
        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(MemoryMarshal.Cast<float, uint>(output.AsSpan()).SequenceEqual(SpecialBits)).IsTrue();
    }

    /// <summary>Checks cancellation and validation before the encoder changes the writer.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CancellationOrWrongPixelCount_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        var destination = new ArrayBufferWriter<byte>();
        var size = new ImageSize(ExampleWidth, 1);
        await Assert.That(() => OpenExrImages.Encode(ExamplePixels, size, destination, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => OpenExrImages.Encode([], size, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks lossless RGBA8 round trips outside hidden colour at zero opacity.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>A task representing the generated trials.</returns>
    [Test]
    public Task Encode_GeneratedBytes_RoundTripsVisibleSamples(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new ByteCase(size, pixels)))
            .SampleAsync(sample => CheckBytesAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Checks the exact bit patterns of generated FLOAT samples after a full round trip.</summary>
    /// <param name="cancellationToken">Cancels the property.</param>
    /// <returns>A task representing the generated trials.</returns>
    [Test]
    public Task Encode_GeneratedFloatBits_PreservesEverySample(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Int.Array[size.RedGreenBlueAlphaByteCount].Select(bits => new FloatCase(size, bits)))
            .SampleAsync(sample => CheckFloatsAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Compares packed linear bytes after associating and recovering straight alpha.</summary>
    /// <param name="sample">The generated raster and dimensions.</param>
    /// <param name="cancellationToken">Cancels the case.</param>
    /// <returns>A task representing the assertions.</returns>
    private static async Task CheckBytesAsync(ByteCase sample, CancellationToken cancellationToken)
    {
        var (size, pixels) = sample;
        var destination = new ArrayBufferWriter<byte>();
        OpenExrEncoder.Encode(pixels, size, destination, cancellationToken);
        var output = new byte[pixels.Length];
        var actual = ImageDecoders.Decode(destination.WrittenMemory, output, cancellationToken);
        var expected = pixels.ToArray();
        for (var index = 0; index < expected.Length; index += ImageSize.PixelBytes)
        {
            if (expected[index + ImageSize.PixelBytes - 1] == 0)
            {
                expected.AsSpan(index, ImageSize.PixelBytes).Clear();
            }
        }

        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Compares decoded FLOAT bits without floating-point equality.</summary>
    /// <param name="sample">The generated raster bits and dimensions.</param>
    /// <param name="cancellationToken">Cancels the case.</param>
    /// <returns>A task representing the assertions.</returns>
    private static async Task CheckFloatsAsync(FloatCase sample, CancellationToken cancellationToken)
    {
        var (size, bits) = sample;
        var destination = new ArrayBufferWriter<byte>();
        OpenExrImages.Encode(MemoryMarshal.Cast<int, float>(bits.AsSpan()), size, destination, cancellationToken);
        var output = new float[bits.Length];
        var actual = OpenExrImages.Decode(destination.WrittenMemory, output, cancellationToken);
        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(MemoryMarshal.Cast<float, int>(output.AsSpan()).SequenceEqual(bits)).IsTrue();
    }

    /// <summary>The generated linear byte input for one image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The packed RGBA bytes.</param>
    private sealed record ByteCase(ImageSize Size, byte[] Pixels);

    /// <summary>The generated FLOAT input for one image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Bits">The raw bits of the packed RGBA samples.</param>
    private sealed record FloatCase(ImageSize Size, int[] Bits);
}
