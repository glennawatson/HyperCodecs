// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks exact RFC 9649 wire cases and bounded round trips for the VP8L encoder.</summary>
public sealed class WebpEncoderTests
{
    /// <summary>The largest row or column count in a generated test case.</summary>
    private const int FuzzDimension = 33;

    /// <summary>The number of generated raster round trips.</summary>
    private const int FuzzCases = 96;

    /// <summary>The repeatable CsCheck seed.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>The byte count of the RIFF identifier and file size.</summary>
    private const int RiffPrefix = sizeof(uint) + sizeof(uint);

    /// <summary>The byte count of the RIFF header up to the VP8L payload.</summary>
    private const int Vp8lOffset = RiffPrefix + sizeof(uint) + sizeof(uint) + sizeof(uint);

    /// <summary>The first byte after the VP8L marker, dimensions and alpha hint.</summary>
    private const int EntropyOffset = Vp8lOffset + 1 + sizeof(uint);

    /// <summary>Checks the complete one-pixel stream, including LSB-first singleton descriptions and alignment.</summary>
    /// <param name="transparent">Whether to use the transparent pixel with a different chunk parity.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after the RIFF byte assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_OnePixel_WritesExactSimpleTrees(bool transparent, CancellationToken cancellationToken)
    {
        byte[] pixels = transparent ? [0x01, 0x00, 0x01, 0x00] : [0x00, 0x01, 0x00, 0xFF];
        byte[] expected = transparent
            ? [.."RIFF"u8, 0x14, 0, 0, 0, .."WEBPVP8L"u8, 0x08, 0, 0, 0, 0x2F, 0, 0, 0, 0x10, 0x88, 0xCC, 0x08]
            : [.."RIFF"u8, 0x16, 0, 0, 0, .."WEBPVP8L"u8, 0x09, 0, 0, 0, 0x2F, 0, 0, 0, 0, 0xC8, 0x88, 0xFE, 0x07, 0];
        var writer = new ArrayBufferWriter<byte>();
        WebpEncoder.Encode(pixels, new(1, 1), writer, cancellationToken);
        await Assert.That(writer.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the predicted image at row and column boundaries, including a reference longer than 4096 pixels.</summary>
    /// <param name="width">The number of pixels per row.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after byte-for-byte comparison.</returns>
    [Test]
    [Arguments(17, 19)]
    [Arguments(1, 33)]
    [Arguments(8_200, 1)]
    public async Task Encode_SteppedAlphaGradient_ReconstructsAllSamples(int width, int height, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        FillGradient(size, pixels);
        var writer = new ArrayBufferWriter<byte>();
        WebpEncoder.Encode(pixels, size, writer, cancellationToken);
        var restored = new byte[pixels.Length];
        var decoded = ImageDecoders.Decode(writer.WrittenMemory, restored, cancellationToken);

        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(restored.AsSpan().SequenceEqual(pixels)).IsTrue();
        await Assert.That(writer.WrittenCount < pixels.Length).IsTrue();
    }

    /// <summary>Verifies the encoder appends to a partially used output writer.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after checking both the old bytes and new RIFF header.</returns>
    [Test]
    public async Task Encode_UsedDestination_PreservesPrefix(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.GetSpan(1)[0] = 0xA5;
        writer.Advance(1);
        WebpEncoder.Encode([0x32, 0x12, 0x01, 0xFF], new(1, 1), writer, cancellationToken);
        await Assert.That(writer.WrittenSpan.StartsWith<byte>([0xA5, .."RIFF"u8])).IsTrue();
    }

    /// <summary>Rejects invalid geometry and stops a canceled call before any output.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task that completes after validating the exceptions and empty writer.</returns>
    [Test]
    public async Task Encode_InvalidOrCancelledInput_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        const int InvalidDimension = 16_385;
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => WebpEncoder.Encode([], new(InvalidDimension, 1), writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => WebpEncoder.Encode([], new(1, 1), writer, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        await Assert.That(() => WebpEncoder.Encode([0, 0, 0, 0], new(1, 1), writer, cancelled.Token)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks exact samples and RIFF lengths for generated nonuniform rasters.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <returns>A task that completes after the generated checks.</returns>
    [Test]
    public Task Encode_GeneratedPixels_RoundTripsAndAccountsForPadding(CancellationToken cancellationToken) =>
        GenerateSamples().SampleAsync(sample => AssertRoundTripAsync(sample, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Gets generated RGBA images whose sizes are small enough for bounded fuzzing.</summary>
    /// <returns>The generator for packed RGBA and matching dimensions.</returns>
    private static Gen<Sample> GenerateSamples() =>
        Gen.Select(Gen.Int[1, FuzzDimension], Gen.Int[1, FuzzDimension], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Sample(size, pixels)));

    /// <summary>Encodes and checks one complete raster and its RIFF boundaries.</summary>
    /// <param name="sample">The generated raster.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after validating this image.</returns>
    private static async Task AssertRoundTripAsync(Sample sample, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        WebpEncoder.Encode(sample.Pixels, sample.Size, writer, cancellationToken);
        var decoded = new byte[sample.Pixels.Length];
        var actual = ImageDecoders.Decode(writer.WrittenMemory, decoded, cancellationToken);
        await Assert.That(actual).IsEqualTo(sample.Size);
        await Assert.That(decoded.AsSpan().SequenceEqual(sample.Pixels)).IsTrue();
        await Assert.That(HasValidRiffLength(writer.WrittenSpan)).IsTrue();
    }

    /// <summary>Checks RIFF's unpadded payload length and the complete file length.</summary>
    /// <param name="file">The synthetic encoded file.</param>
    /// <returns>Whether both lengths and any padding byte agree with the file.</returns>
    private static bool HasValidRiffLength(ReadOnlySpan<byte> file)
    {
        var riffLength = BinaryPrimitives.ReadUInt32LittleEndian(file[sizeof(uint)..]);
        var chunkLength = BinaryPrimitives.ReadUInt32LittleEndian(file[(Vp8lOffset - sizeof(uint))..]);
        var pad = chunkLength & 1;
        return riffLength == (uint)(file.Length - RiffPrefix)
            && chunkLength >= EntropyOffset - Vp8lOffset
            && Vp8lOffset + chunkLength + pad == (uint)file.Length
            && (pad == 0 || file[^1] == 0);
    }

    /// <summary>Builds scan lines with small differences and preserved color under zero alpha.</summary>
    /// <param name="size">The dimensions.</param>
    /// <param name="pixels">The packed RGBA output.</param>
    private static void FillGradient(ImageSize size, Span<byte> pixels)
    {
        const int Blue = 2;
        const int Alpha = 3;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var offset = ((y * size.Width) + x) * ImageSize.PixelBytes;
                pixels[offset] = (byte)x;
                pixels[offset + 1] = (byte)y;
                pixels[offset + Blue] = (byte)(x + y);
                pixels[offset + Alpha] = (byte)y;
            }
        }
    }

    /// <summary>The packed bytes and dimensions of a generated image.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Pixels">The input RGBA bytes.</param>
    private sealed record Sample(ImageSize Size, byte[] Pixels);
}
