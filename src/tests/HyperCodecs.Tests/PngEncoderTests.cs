// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks wire-format bytes and straight-alpha preservation for PNG writing.</summary>
public sealed class PngEncoderTests
{
    /// <summary>The size of the PNG signature, before the first chunk.</summary>
    private const int SignatureLength = sizeof(ulong);

    /// <summary>The file offset of the IHDR interlace method.</summary>
    private const int InterlaceMethod = 28;

    /// <summary>The size limit for generated widths and heights.</summary>
    private const int MaximumDimension = 65;

    /// <summary>The number of checked images in the bounded fuzz test.</summary>
    private const int FuzzIterations = 128;

    /// <summary>The timeout for the generated-image test in milliseconds.</summary>
    private const int FuzzTimeoutMilliseconds = 30_000;

    /// <summary>Checks IHDR, IEND and exact filtered bytes against PNG (2003) sections 9 and 11.2.</summary>
    /// <param name="cancellationToken">Cancels encoding and PNG chunk validation.</param>
    /// <returns>A task that completes when the expected bytes match.</returns>
    [Test]
    public async Task Encode_StraightRedGreenBlueAlpha8_WritesExpectedHeaderAndScanlines(CancellationToken cancellationToken)
    {
        const int Dimension = 2;
        var size = new ImageSize(Dimension, Dimension);
        var pixels = Convert.FromHexString("F01080000F20FF8010A070017F0122FF");
        var expectedHeader = Convert.FromHexString("89504E470D0A1A0A0000000D4948445200000002000000020806000000");
        var expectedEnd = Convert.FromHexString("0000000049454E44AE426082");
        var expectedScanlines = Convert.FromHexString("01F01080001F107F80042090F0017061237F");
        var destination = new ArrayBufferWriter<byte>();

        PngEncoder.Encode(pixels, size, destination, cancellationToken);

        var encoded = destination.WrittenMemory;
        await Assert.That(encoded.Span[..expectedHeader.Length].SequenceEqual(expectedHeader)).IsTrue();
        await Assert.That(encoded.Span[^expectedEnd.Length..].SequenceEqual(expectedEnd)).IsTrue();
        var compressed = ReadCompressedRows(encoded.Span, cancellationToken, out var chunks);
        var actual = Inflate(compressed, expectedScanlines.Length);
        await Assert.That(chunks).IsEqualTo(1);
        await Assert.That(actual.AsSpan().SequenceEqual(expectedScanlines)).IsTrue();
    }

    /// <summary>Checks the pass order, omitted empty passes and pass-local filtering on a three by three PNG.</summary>
    /// <param name="cancellationToken">Cancels encoding and PNG chunk validation.</param>
    /// <returns>A task that completes when the exact wire bytes match.</returns>
    [Test]
    public async Task Encode_Adam7_WritesOnlyNonemptyPassesWithIndependentFilters(CancellationToken cancellationToken)
    {
        const int Edge = 3;
        var pixels = Convert.FromHexString("10203040203040505060708001020300111213102122232090A0B0C0B0C0D0E0A0B0C0D0");
        var expected = Convert.FromHexString("0110203040" + "0150607080" + "0190A0B0C010101010" + "01203040500490909090" + "01010203001010101010101010");
        var destination = new ArrayBufferWriter<byte>();

        PngEncoder.Encode(pixels, new(Edge, Edge), interlaced: true, destination, cancellationToken);

        await Assert.That(destination.WrittenSpan[InterlaceMethod]).IsEqualTo((byte)1);
        var compressed = ReadCompressedRows(destination.WrittenSpan, cancellationToken, out _);
        var scanlines = Inflate(compressed, expected.Length);
        await Assert.That(scanlines.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks sparse block continuations across chunk boundaries, including the Paeth left neighbour.</summary>
    /// <param name="cancellationToken">Cancels both codecs.</param>
    /// <returns>A task that completes when the pixel bytes are checked.</returns>
    [Test]
    public async Task Encode_WideAdam7_RoundTripsSparseAndDenseContinuations(CancellationToken cancellationToken)
    {
        const int Width = 9_001;
        const int Height = 17;
        var size = new ImageSize(Width, Height);
        await Assert.That(RoundTrips(size, CreateNoisyPixels(size), interlaced: true, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that a mismatched RGBA buffer is rejected before writing any bytes.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes when the writer is checked.</returns>
    [Test]
    public async Task Encode_Adam7WithMissingPixels_DoesNotWrite(CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => PngEncoder.Encode([], new(1, 1), interlaced: true, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks narrow rows, SIMD tails and a row larger than the filter buffer.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when the pixels match.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(1, 17)]
    [Arguments(14, 3)]
    [Arguments(4107, 3)]
    public async Task Encode_RedGreenBlueAlphaRows_RoundTripsLosslessly(int width, int height, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, height);
        var pixels = CreateNoisyPixels(size);
        await Assert.That(RoundTrips(size, pixels, interlaced: false, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that a large incompressible image is represented by multiple consecutive IDAT chunks.</summary>
    /// <param name="cancellationToken">Cancels encoding and PNG chunk validation.</param>
    /// <returns>A task that completes when the bounded chunks have been validated.</returns>
    [Test]
    public async Task Encode_LargeNoisyImage_SplitsIdatPayload(CancellationToken cancellationToken)
    {
        const int Dimension = 129;
        var size = new ImageSize(Dimension, Dimension);
        var destination = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(CreateNoisyPixels(size), size, destination, cancellationToken);
        _ = ReadCompressedRows(destination.WrittenSpan, cancellationToken, out var chunks);
        await Assert.That(chunks).IsGreaterThan(1);
    }

    /// <summary>Checks that cancellation before the first write leaves the buffer untouched.</summary>
    /// <returns>A task that completes when cancellation is observed.</returns>
    [Test]
    public async Task Encode_PreCancelledOperation_DoesNotWrite()
    {
        var destination = new ArrayBufferWriter<byte>();
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => PngEncoder.Encode([0x11, 0x22, 0x33, 0x44], new(1, 1), destination, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks losslessness over generated dimensions and arbitrary channel values, including alpha.</summary>
    /// <param name="interlaced">Whether to produce Adam7 passes.</param>
    /// <param name="cancellationToken">Cancels image generation and round trips.</param>
    /// <returns>A task that completes after the bounded generated cases.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task Encode_GeneratedPixels_RoundTripsLosslessly(bool interlaced, CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        var tested = 0;
        var images = Gen.Select(Gen.Int[1, MaximumDimension], Gen.Int[1, MaximumDimension], static (width, height) => new ImageSize(width, height))
            .SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Sample(size, pixels)));
        images.Sample(
            image =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                tested++;
                return RoundTrips(image.Size, image.Pixels, interlaced, cancellationToken);
            },
            seed: Seed,
            iter: FuzzIterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Builds reproducible, hard-to-compress input without a fixture file.</summary>
    /// <param name="size">The pixel dimensions.</param>
    /// <returns>The complete RGBA buffer.</returns>
    private static byte[] CreateNoisyPixels(ImageSize size)
    {
        const int Seed = 17_033;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        random.NextBytes(pixels);
        return pixels;
    }

    /// <summary>Checks dimensions and physical channel bytes through the public decoder.</summary>
    /// <param name="size">The intended dimensions.</param>
    /// <param name="pixels">The intended channel bytes.</param>
    /// <param name="interlaced">Whether to encode with Adam7.</param>
    /// <param name="cancellationToken">Cancels both codecs.</param>
    /// <returns>Whether the RGBA bytes and dimensions survive the round trip.</returns>
    private static bool RoundTrips(ImageSize size, byte[] pixels, bool interlaced, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(pixels, size, interlaced, destination, cancellationToken);
        var decoded = new byte[pixels.Length];
        var actualSize = ImageDecoders.Decode(destination.WrittenMemory, decoded, cancellationToken);
        return actualSize == size && decoded.AsSpan().SequenceEqual(pixels);
    }

    /// <summary>Validates the chunk CRCs and collects the contiguous zlib stream.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <param name="chunks">The number of consecutive IDAT chunks.</param>
    /// <returns>The compressed scanlines.</returns>
    /// <exception cref="InvalidDataException">The image chunks are not in the encoder's declared order.</exception>
    private static byte[] ReadCompressedRows(ReadOnlySpan<byte> source, CancellationToken cancellationToken, out int chunks)
    {
        var position = SignatureLength;
        var header = PngChunk.Read(source, ref position, cancellationToken);
        if (header.Type != PngChunk.Header)
        {
            throw new InvalidDataException("The PNG does not start with IHDR.");
        }

        var compressed = new ArrayBufferWriter<byte>();
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        chunks = 0;
        while (chunk.Type == PngChunk.ImageData)
        {
            compressed.Write(chunk.Data(source));
            chunks++;
            chunk = PngChunk.Read(source, ref position, cancellationToken);
        }

        if (chunks == 0 || chunk.Type != PngChunk.End || chunk.Length != 0 || position != source.Length)
        {
            throw new InvalidDataException("The PNG does not end with IDAT followed by IEND.");
        }

        return compressed.WrittenSpan.ToArray();
    }

    /// <summary>Independently inflates the IDAT payload without interpreting PNG filters.</summary>
    /// <param name="compressed">The collected zlib bytes.</param>
    /// <param name="length">The expected filtered byte count.</param>
    /// <returns>The exact filter codes and samples stored in the image.</returns>
    /// <exception cref="InvalidDataException">The zlib stream is longer than expected.</exception>
    private static byte[] Inflate(byte[] compressed, int length)
    {
        using var source = new MemoryStream(compressed, writable: false);
        using var zlib = new ZLibStream(source, CompressionMode.Decompress);
        var scanlines = new byte[length];
        zlib.ReadExactly(scanlines);
        if (zlib.ReadByte() != -1)
        {
            throw new InvalidDataException("The PNG has more scanline bytes than expected.");
        }

        return scanlines;
    }

    /// <summary>One bounded generated raster.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Pixels">The packed RGBA bytes.</param>
    private sealed record Sample(ImageSize Size, byte[] Pixels);
}
