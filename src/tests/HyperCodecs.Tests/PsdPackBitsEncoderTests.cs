// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>Verifies independently framed PackBits planes in PSD and PSB composites.</summary>
public sealed class PsdPackBitsEncoderTests
{
    /// <summary>The width of the exact mixed-run sample.</summary>
    private const int SampleWidth = 3;

    /// <summary>The height of the exact mixed-run sample.</summary>
    private const int SampleHeight = 2;

    /// <summary>The byte offset of the PSD compression field when there are no layers.</summary>
    private const int PsdCompressionOffset = 38;

    /// <summary>The byte offset of the PSB compression field when there are no layers.</summary>
    private const int PsbCompressionOffset = 42;

    /// <summary>The width of the PSB test row whose encoding cannot fit in a ushort.</summary>
    private const int WidePsbWidth = 70_000;

    /// <summary>The PackBits byte count of an entirely literal 70,000-pixel row.</summary>
    private const uint WidePackedLength = 70_547;

    /// <summary>The number of pixels in the repeat packet boundary test.</summary>
    private const int RepeatRowWidth = 260;

    /// <summary>The number of distinct leading samples before the vector-detected repeat.</summary>
    private const int VectorLiteralLength = 15;

    /// <summary>The length of the repeat after the literals.</summary>
    private const int ShortRepeatLength = 3;

    /// <summary>The greatest generated width, including rows exceeding one packet.</summary>
    private const int MaximumWidth = 177;

    /// <summary>The greatest generated height.</summary>
    private const int MaximumHeight = 13;

    /// <summary>The number of generated cases per file version.</summary>
    private const int FuzzCases = 96;

    /// <summary>A fixed CsCheck seed for reproducing generated images.</summary>
    private const string FuzzSeed = "0N0XIzNsQ0O2";

    /// <summary>Gets opaque red-green-blue rows with different PackBits runs in each channel.</summary>
    private static ReadOnlySpan<byte> MixedPixels =>
    [
        0x11, 0x21, 0x31, 0xFF, 0x11, 0x22, 0x31, 0xFF, 0x11, 0x23, 0x31, 0xFF,
        0x41, 0x51, 0x61, 0xFF, 0x42, 0x51, 0x62, 0xFF, 0x43, 0x51, 0x63, 0xFF,
    ];

    /// <summary>Gets the length table if each entry is two bytes, in channel-major order.</summary>
    private static ReadOnlySpan<byte> PsdRowSizes => [0, 0x02, 0, 0x04, 0, 0x04, 0, 0x02, 0, 0x02, 0, 0x04];

    /// <summary>Gets the same length table with four-byte PSB entries.</summary>
    private static ReadOnlySpan<byte> PsbRowSizes =>
        [0, 0, 0, 0x02, 0, 0, 0, 0x04, 0, 0, 0, 0x04, 0, 0, 0, 0x02, 0, 0, 0, 0x02, 0, 0, 0, 0x04];

    /// <summary>Gets the independent repeat and literal packets of the mixed-run sample.</summary>
    private static ReadOnlySpan<byte> MixedPackets =>
        [0xFE, 0x11, 0x02, 0x41, 0x42, 0x43, 0x02, 0x21, 0x22, 0x23, 0xFE, 0x51, 0xFE, 0x31, 0x02, 0x61, 0x62, 0x63];

    /// <summary>Verifies the compression marker, byte-count table, planar scanline order and packet bytes.</summary>
    /// <param name="large">Whether to write the PSB variant.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePackBits_TwoRows_WritesExactTableAndPackets(bool large, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        Encode(MixedPixels, new(SampleWidth, SampleHeight), writer, large, cancellationToken);
        var offset = large ? PsbCompressionOffset : PsdCompressionOffset;
        var rowSizes = large ? PsbRowSizes : PsdRowSizes;
        var composite = writer.WrittenSpan[offset..];
        var marker = BinaryPrimitives.ReadUInt16BigEndian(composite);
        var tableMatches = composite.Slice(sizeof(ushort), rowSizes.Length).SequenceEqual(rowSizes);
        var payloadMatches = composite[(sizeof(ushort) + rowSizes.Length)..].SequenceEqual(MixedPackets);
        await Assert.That(marker).IsEqualTo((ushort)1);
        await Assert.That(tableMatches).IsTrue();
        await Assert.That(payloadMatches).IsTrue();
    }

    /// <summary>Verifies that the repeat packet limit never emits the reserved no-operation control.</summary>
    /// <param name="cancellationToken">Cancels compression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackets_LongRepeat_SplitsAtOneHundredTwentyEight(CancellationToken cancellationToken)
    {
        var row = new byte[RepeatRowWidth];
        row.AsSpan().Fill(0x3A);
        var packed = new byte[PsdPackBitsPackets.MaximumEncodedLength(row.Length)];
        var length = PsdPackBitsPackets.Encode(row, packed, cancellationToken);
        ReadOnlySpan<byte> expected = [0x81, 0x3A, 0x81, 0x3A, 0xFD, 0x3A];
        await Assert.That(packed.AsSpan(0, length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that the first repeated triple is found inside a SIMD scan of literal bytes.</summary>
    /// <param name="cancellationToken">Cancels compression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackets_RepeatAfterLiterals_SplitsAtFirstRepeatedByte(CancellationToken cancellationToken)
    {
        var row = new byte[VectorLiteralLength + ShortRepeatLength + 1];
        for (var index = 0; index < VectorLiteralLength; index++)
        {
            row[index] = (byte)index;
        }

        row.AsSpan(VectorLiteralLength, ShortRepeatLength).Fill(0xA1);
        row[^1] = 0x99;
        var packed = new byte[PsdPackBitsPackets.MaximumEncodedLength(row.Length)];
        var length = PsdPackBitsPackets.Encode(row, packed, cancellationToken);
        ReadOnlySpan<byte> expected = [VectorLiteralLength - 1, ..row.AsSpan(0, VectorLiteralLength), 0xFE, 0xA1, 0, 0x99];
        await Assert.That(packed.AsSpan(0, length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that PSB writes the complete length of a scanline exceeding 65,535 bytes.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePsbPackBits_WideLiteralRow_PreservesFullLength(CancellationToken cancellationToken)
    {
        var size = new ImageSize(WidePsbWidth, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var sample = 0; sample < WidePsbWidth; sample++)
        {
            var offset = sample * ImageSize.PixelBytes;
            var value = unchecked((byte)sample);
            pixels[offset] = value;
            pixels[offset + 1] = value;
            pixels[offset + sizeof(ushort)] = value;
            pixels[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        PsdEncoder.EncodePsbPackBits(pixels, size, writer, cancellationToken);
        var length = BinaryPrimitives.ReadUInt32BigEndian(writer.WrittenSpan[(PsbCompressionOffset + sizeof(ushort))..]);
        var output = new byte[pixels.Length];
        var actualSize = ImageDecoders.Decode(writer.WrittenMemory, output, cancellationToken);
        await Assert.That(length).IsEqualTo(WidePackedLength);
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks generated opaque and transparent images without quantizing their RGBA8 values.</summary>
    /// <param name="large">Whether to write PSB rather than PSD.</param>
    /// <param name="cancellationToken">Cancels generation, compression and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task EncodePackBits_GeneratedPixels_RoundTripsEverySample(bool large, CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Select(
                Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
                Gen.Bool,
                (pixels, opaque) => new SampleImage(size, pixels, opaque)))
            .SampleAsync(sample => AssertRoundTripAsync(sample, large, cancellationToken), seed: FuzzSeed, iter: FuzzCases, threads: 1);

    /// <summary>Compares a compressed round trip with its complete source raster.</summary>
    /// <param name="sample">The generated pixels and dimensions.</param>
    /// <param name="large">Whether to write PSB.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertRoundTripAsync(SampleImage sample, bool large, CancellationToken cancellationToken)
    {
        var (size, pixels, opaque) = sample;
        if (opaque)
        {
            for (var offset = ImageSize.PixelBytes - 1; offset < pixels.Length; offset += ImageSize.PixelBytes)
            {
                pixels[offset] = byte.MaxValue;
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        Encode(pixels, size, writer, large, cancellationToken);
        var output = new byte[pixels.Length];
        var actualSize = ImageDecoders.Decode(writer.WrittenMemory, output, cancellationToken);
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Selects the document version for the same PackBits raster.</summary>
    /// <param name="pixels">The packed RGBA8 raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="writer">The destination.</param>
    /// <param name="large">Whether to write PSB.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, ArrayBufferWriter<byte> writer, bool large, CancellationToken cancellationToken)
    {
        if (large)
        {
            PsdEncoder.EncodePsbPackBits(pixels, size, writer, cancellationToken);
            return;
        }

        PsdEncoder.EncodePsdPackBits(pixels, size, writer, cancellationToken);
    }

    /// <summary>Pairs generated pixels with their dimensions and an optional opacity override.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The packed RGBA8 bytes.</param>
    /// <param name="Opaque">Whether to replace opacity bytes with 255.</param>
    private sealed record SampleImage(ImageSize Size, byte[] Pixels, bool Opaque);
}
