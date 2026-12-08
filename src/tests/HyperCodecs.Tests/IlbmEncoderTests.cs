// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.IffIlbm;

namespace HyperCodecs.Tests;

/// <summary>Checks deep ILBM output against the wire layout and against decoded pixels.</summary>
public sealed class IlbmEncoderTests
{
    /// <summary>The width of the three-pixel masked example.</summary>
    private const int MaskedWidth = 3;

    /// <summary>The first visible alpha sample.</summary>
    private const byte AlphaThreshold = 128;

    /// <summary>The output byte offset of the masking field.</summary>
    private const int MaskingOffset = 29;

    /// <summary>The output byte offset of the BODY length.</summary>
    private const int BodyLengthOffset = 44;

    /// <summary>The BODY length of an unmasked row stored in one word per color plane.</summary>
    private const int OpaqueBodyLength = 48;

    /// <summary>The largest generated width, covering vector blocks, word boundaries, and their tails.</summary>
    private const int GeneratedWidth = 67;

    /// <summary>The largest generated height.</summary>
    private const int GeneratedHeight = 11;

    /// <summary>The fixed budget for generated cases.</summary>
    private const int GeneratedCases = 128;

    /// <summary>The deterministic CsCheck starting state.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Checks FORM and BODY lengths, component plane order, alignment, and binary alpha.</summary>
    /// <param name="cancellationToken">Cancels writing the image.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MixedAlphaWithDistinctChannels_WritesExactForm(CancellationToken cancellationToken)
    {
        const string Expected = "464F524D0000005A494C424D"
            + "424D4844000000140003000100000000180100000000010100030001"
            + "424F445900000032"
            + "80000000000000000000000000004000"
            + "00008000000000000000000040000000"
            + "00000000800000000000400000000000"
            + "6000";
        var output = new ArrayBufferWriter<byte>();

        IlbmEncoder.Encode([0x01, 0x02, 0x04, 0x7F, 0x80, 0x40, 0x20, 0x80, 0, 0, 0, 0xFF], new(MaskedWidth, 1), output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Confirms that a value exactly at the threshold is opaque without a mask plane.</summary>
    /// <param name="cancellationToken">Cancels writing the image.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OpaqueAfterQuantization_OmitsMaskPlane(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();

        IlbmEncoder.Encode([0xAB, 0x54, 0x27, AlphaThreshold], new(1, 1), output, cancellationToken);

        await Assert.That(output.WrittenSpan[MaskingOffset]).IsEqualTo((byte)0);
        await Assert.That(BinaryPrimitives.ReadInt32BigEndian(output.WrittenSpan[BodyLengthOffset..])).IsEqualTo(OpaqueBodyLength);
        await Assert.That(output.WrittenCount).IsEqualTo(BodyLengthOffset + sizeof(uint) + OpaqueBodyLength);
    }

    /// <summary>Rejects dimensions that cannot be stored in BMHD without writing a partial FORM.</summary>
    /// <param name="cancellationToken">Cancels writing the image.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WidthOutOfRange_LeavesWriterEmpty(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var size = new ImageSize(ushort.MaxValue + 1, 1);

        await Assert.That(() => IlbmEncoder.Encode([], size, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Honors cancellation before writing IFF metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesWriterEmpty()
    {
        var output = new ArrayBufferWriter<byte>();
        var cancelled = new CancellationToken(canceled: true);

        await Assert.That(() => IlbmEncoder.Encode([0, 0, 0, 0], new(1, 1), output, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Fuzzes raster sizes and samples, checking SIMD plane parity and the quantized round trip.</summary>
    /// <param name="cancellationToken">Cancels the bounded generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Encode_GeneratedRaster_PreservesRedGreenBlueAndThresholdsAlpha(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, GeneratedWidth], Gen.Int[1, GeneratedHeight], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new GeneratedImage(size, pixels)))
            .SampleAsync(sample => CheckGeneratedImageAsync(sample, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);

    /// <summary>Asserts that the encoded form is readable and matches every expected sample.</summary>
    /// <param name="image">The generated image.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the generated check.</returns>
    private static async Task CheckGeneratedImageAsync(GeneratedImage image, CancellationToken cancellationToken)
    {
        var (size, pixels) = image;
        var output = new ArrayBufferWriter<byte>();
        IlbmEncoder.Encode(pixels, size, output, cancellationToken);

        var actual = new byte[pixels.Length];
        var actualSize = ImageDecoders.Decode(output.WrittenMemory, actual, cancellationToken);
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(actual.AsSpan().SequenceEqual(QuantizedPixels(pixels))).IsTrue();
        await Assert.That(PlanesAgree(pixels, size.Width, cancellationToken)).IsTrue();
    }

    /// <summary>Builds the expected RGBA raster from the documented alpha threshold.</summary>
    /// <param name="pixels">The unquantized source samples.</param>
    /// <returns>The full-precision RGB and binary alpha values.</returns>
    private static byte[] QuantizedPixels(ReadOnlySpan<byte> pixels)
    {
        var expected = pixels.ToArray();
        for (var alpha = ImageSize.PixelBytes - 1; alpha < expected.Length; alpha += ImageSize.PixelBytes)
        {
            expected[alpha] = expected[alpha] >= AlphaThreshold ? byte.MaxValue : (byte)0;
        }

        return expected;
    }

    /// <summary>Compares the two row kernels including word padding and mask bits.</summary>
    /// <param name="pixels">The RGBA raster whose first row to compare.</param>
    /// <param name="width">The number of pixels in that row.</param>
    /// <param name="cancellationToken">Cancels converting the row.</param>
    /// <returns>Whether scalar and vector output agree.</returns>
    private static bool PlanesAgree(ReadOnlySpan<byte> pixels, int width, CancellationToken cancellationToken)
    {
        var header = new IlbmHeader(new(width, 1), IlbmEncoder.ColorPlanes, IlbmMask.Plane, IlbmHeader.Uncompressed, 0);
        var length = header.PlaneBytes * header.StoredPlanes;
        var scalar = new byte[length];
        var vector = new byte[length];
        var row = pixels[..(width * ImageSize.PixelBytes)];
        IlbmEncodeRows.Write(row, scalar, header, vectorize: false, cancellationToken);
        IlbmEncodeRows.Write(row, vector, header, IlbmEncodeRows.CanVectorize, cancellationToken);
        return scalar.AsSpan().SequenceEqual(vector);
    }

    /// <summary>A generated raster and its dimensions.</summary>
    /// <param name="Size">The sample dimensions.</param>
    /// <param name="Pixels">The packed straight-alpha RGBA bytes.</param>
    private sealed record GeneratedImage(ImageSize Size, byte[] Pixels);
}
