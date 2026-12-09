// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks the classic TIFF writer's exact layout and straight-alpha roundtrips.</summary>
public sealed class TiffEncoderTests
{
    /// <summary>The largest generated width in pixels.</summary>
    private const int MaximumGeneratedWidth = 64;

    /// <summary>The largest generated height in rows, allowing both short and multiple strips.</summary>
    private const int MaximumGeneratedHeight = 160;

    /// <summary>The number of generated image cases.</summary>
    private const int GeneratedCases = 96;

    /// <summary>Checks every output byte of a one-pixel straight-alpha TIFF against its 14 TIFF 6.0 fields.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeOnePixelWritesClassicTiffDirectory(CancellationToken cancellationToken)
    {
        const string Expected = "49492A00080000000E00"
            + "000104000100000001000000"
            + "010104000100000001000000"
            + "0201030004000000B6000000"
            + "030103000100000001000000"
            + "060103000100000002000000"
            + "1101040001000000CE000000"
            + "150103000100000004000000"
            + "160104000100000001000000"
            + "170104000100000004000000"
            + "1A01050001000000BE000000"
            + "1B01050001000000C6000000"
            + "1C0103000100000001000000"
            + "280103000100000001000000"
            + "520103000100000002000000"
            + "000000000800080008000800"
            + "01000000010000000100000001000000"
            + "11223340";
        var output = new ArrayBufferWriter<byte>();
        TiffEncoder.Encode([0x11, 0x22, 0x33, 0x40], new(1, 1), output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks a four-row strip, a short final strip, and a row wider than the strip target.</summary>
    /// <param name="width">The fixture width in pixels.</param>
    /// <param name="height">The fixture height in rows.</param>
    /// <param name="expectedTables">The complete little-endian StripOffsets and StripByteCounts arrays.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(512, 9, "E6000000E6200000E6400000002000000020000000080000")]
    [Arguments(2_500, 2, "DE000000EE2700001027000010270000")]
    public async Task EncodeMultiStripWritesExactBoundsAndRoundTrips(int width, int height, string expectedTables, CancellationToken cancellationToken)
    {
        const int StripTablesOffset = 206;
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var rowBytes = width * ImageSize.PixelBytes;
        for (var row = 0; row < height; row++)
        {
            pixels.AsSpan(row * rowBytes, rowBytes).Fill((byte)(row + 1));
        }

        var encoded = new ArrayBufferWriter<byte>();
        TiffEncoder.Encode(pixels, size, encoded, cancellationToken);
        var tables = Convert.FromHexString(expectedTables);
        var actualTables = Convert.ToHexString(encoded.WrittenSpan.Slice(StripTablesOffset, tables.Length));
        await Assert.That(actualTables).IsEqualTo(expectedTables);
        await Assert.That(TiffImages.GetPageCount(encoded.WrittenMemory, cancellationToken)).IsEqualTo(1);

        var decoded = new byte[pixels.Length];
        var decodedSize = TiffImages.Decode(encoded.WrittenMemory, 0, decoded, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks independently compressed full and partial strips using the seekable and memory readers.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>The written compression tag, dimensions, and lossless sample assertions.</returns>
    [Test]
    public async Task Encode_ZstandardStrips_RoundTripStraightAlpha(CancellationToken cancellationToken)
    {
        const int Width = 513;
        const int Height = 37;
        const int RowLength = Width * ImageSize.PixelBytes;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var row = 0; row < Height; row++)
        {
            pixels.AsSpan(row * RowLength, RowLength).Fill((byte)(row + 1));
        }

        var encoded = new ArrayBufferWriter<byte>();
        TiffImages.Encode(pixels, size, encoded, TiffEncodingCompression.Zstandard, cancellationToken);
        var layout = TiffPageLayout.Read(encoded.WrittenSpan, 0, cancellationToken);
        var compression = layout.Coding.Compression;
        var stripCount = layout.Segments;
        await Assert.That(compression).IsEqualTo((uint)TiffEncodingCompression.Zstandard);
        await Assert.That(stripCount > 1).IsTrue();
        await Assert.That(encoded.WrittenCount < pixels.Length).IsTrue();
        var memory = new byte[pixels.Length];
        var streamed = new byte[pixels.Length];
        await using var source = new MemoryStream(encoded.WrittenSpan.ToArray(), false);
        await Assert.That(TiffImages.Decode(encoded.WrittenMemory, 0, memory, cancellationToken)).IsEqualTo(size);
        await Assert.That(await TiffStreams.DecodeAsync(source, streamed, cancellationToken)).IsEqualTo(size);
        await Assert.That(memory.AsSpan().SequenceEqual(pixels)).IsTrue();
        await Assert.That(streamed.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Checks that an encode canceled at entry leaves the writer unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeCanceledInputDoesNotAdvanceWriter()
    {
        var output = new ArrayBufferWriter<byte>();
        var canceled = new CancellationToken(canceled: true);
        await Assert.That(() => TiffEncoder.Encode([0, 0, 0, 0], new(1, 1), output, canceled)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks the row boundary and exact repeat and literal controls from TIFF 6.0 section 9.</summary>
    /// <param name="cancellationToken">Cancels strip encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackBitsWritesIndependentRowPackets(CancellationToken cancellationToken)
    {
        const int TwoPixels = 2;
        const int TwoRows = 2;
        var size = new ImageSize(TwoPixels, TwoRows);
        byte[] source = [0xAA, 0xAA, 0xAA, 0xEE, 0x33, 0x44, 0x55, 0xAA, 0xAA, 0xAA, 0xAA, 0x12, 0x34, 0x56, 0x78, 0xAA];
        var encoded = new ArrayBufferWriter<byte>();
        TiffEncoder.Encode(source, size, encoded, TiffEncodingCompression.PackBits, cancellationToken);
        var strip = InspectFirstStrip(encoded.WrittenMemory, cancellationToken);
        await Assert.That(strip.Compression).IsEqualTo((uint)TiffEncodingCompression.PackBits);
        await Assert.That(strip.Prediction).IsFalse();
        await Assert.That(Convert.ToHexString(strip.Bytes.Span)).IsEqualTo("FEAA04EE334455AAFEAA0412345678AA");
    }

    /// <summary>Checks the 128-byte PackBits packet limit and that a full run does not emit a no-op.</summary>
    /// <param name="cancellationToken">Cancels strip encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackBitsSplitsLongRepeatsAt128Bytes(CancellationToken cancellationToken)
    {
        const int Width = 64;
        const byte Sample = 0xAA;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(Sample);
        var encoded = new ArrayBufferWriter<byte>();
        TiffEncoder.Encode(pixels, size, encoded, TiffEncodingCompression.PackBits, cancellationToken);
        var strip = InspectFirstStrip(encoded.WrittenMemory, cancellationToken);
        await Assert.That(Convert.ToHexString(strip.Bytes.Span)).IsEqualTo("81AA81AA");
    }

    /// <summary>Checks horizontal component differences and the widened EOI at the TIFF early-change boundary.</summary>
    /// <param name="cancellationToken">Cancels strip encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeLzwWritesPredictedCodesAndWidensEndCode(CancellationToken cancellationToken)
    {
        const int Width = 64;
        const int LiteralCount = 252;
        var size = new ImageSize(Width, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pixels.Length; index++)
        {
            var residual = index < LiteralCount ? index : index - LiteralCount;
            var predecessor = index < ImageSize.PixelBytes ? 0 : pixels[index - ImageSize.PixelBytes];
            pixels[index] = unchecked((byte)(residual + predecessor));
        }

        var encoded = new ArrayBufferWriter<byte>();
        TiffEncoder.Encode(pixels, size, encoded, TiffEncodingCompression.Lzw, cancellationToken);
        var strip = InspectFirstStrip(encoded.WrittenMemory, cancellationToken);
        await Assert.That(strip.Compression).IsEqualTo((uint)TiffEncodingCompression.Lzw);
        await Assert.That(strip.Prediction).IsTrue();
        await Assert.That(MatchesEarlyChangeCodes(strip.Bytes.Span, LiteralCount)).IsTrue();
    }

    /// <summary>Checks shrinkable image dimensions and arbitrary channel values, including transparent pixels with nonzero red-green-blue.</summary>
    /// <param name="compression">The strip compression used by all generated images in the test.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding of generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(TiffEncodingCompression.Uncompressed)]
    [Arguments(TiffEncodingCompression.PackBits)]
    [Arguments(TiffEncodingCompression.Lzw)]
    public async Task EncodeGeneratedImagesPreservesDimensionsAndSamples(TiffEncodingCompression compression, CancellationToken cancellationToken)
    {
        var images = Gen.SelectMany(
            Gen.Int[1, MaximumGeneratedWidth],
            Gen.Int[1, MaximumGeneratedHeight],
            static (width, height) => GeneratePixels(new(width, height)));
        await Assert.That(() => images.Sample(
            image => RoundTrips(image, compression, cancellationToken),
            iter: GeneratedCases,
            threads: 1)).ThrowsNothing();
    }

    /// <summary>Checks the exact code sequence that widens only after emitting the final prefix.</summary>
    /// <param name="encoded">The raw LZW strip.</param>
    /// <param name="literals">The number of initial unique literals.</param>
    /// <returns>Whether the codes and widths agree with TIFF 6.0 section 13.</returns>
    private static bool MatchesEarlyChangeCodes(ReadOnlySpan<byte> encoded, int literals)
    {
        const uint ClearCode = 256;
        const uint EndCode = 257;
        const uint StringZeroOne = 258;
        const uint StringTwoThree = 260;
        const int OriginalWidth = 9;
        var bits = new MostSignificantBitReader(encoded);
        if (bits.Read(OriginalWidth) != ClearCode)
        {
            return false;
        }

        for (var code = 0U; code < (uint)literals; code++)
        {
            if (bits.Read(OriginalWidth) != code)
            {
                return false;
            }
        }

        return bits.Read(OriginalWidth) == StringZeroOne
            && bits.Read(OriginalWidth) == StringTwoThree
            && bits.Read(OriginalWidth + 1) == EndCode
            && !bits.IsOverrun;
    }

    /// <summary>Finds the first encoded strip and its declared compression without decoding it.</summary>
    /// <param name="source">The newly encoded TIFF.</param>
    /// <param name="cancellationToken">Cancels image file directory discovery.</param>
    /// <returns>The strip bytes, codec and predictor setting.</returns>
    private static EncodedStrip InspectFirstStrip(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        var layout = TiffPageLayout.Read(source.Span, 0, cancellationToken);
        return new(source[layout.GetEncodedSegmentRange(source.Length, 0, 0)], layout.Coding.Compression, layout.Samples.HorizontalPredictor);
    }

    /// <summary>Generates exactly one RGBA8 value for every sample in the shape.</summary>
    /// <param name="size">The generated image dimensions.</param>
    /// <returns>The shape paired with a shrinkable byte array.</returns>
    private static Gen<GeneratedImage> GeneratePixels(ImageSize size)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        return Gen.Select(Gen.Byte.Array[length, length], pixels => new GeneratedImage(size, pixels));
    }

    /// <summary>Checks both metadata probing and lossless RGBA8 decoding of the generated page.</summary>
    /// <param name="image">The generated image.</param>
    /// <param name="compression">The selected strip encoding.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>Whether both dimensions and pixel samples match.</returns>
    private static bool RoundTrips(GeneratedImage image, TiffEncodingCompression compression, CancellationToken cancellationToken)
    {
        var (size, pixels) = image;
        var encoded = new ArrayBufferWriter<byte>();
        var output = new byte[pixels.Length];
        TiffEncoder.Encode(pixels, size, encoded, compression, cancellationToken);
        return TiffImages.GetSize(encoded.WrittenSpan, 0, cancellationToken) == size
            && TiffImages.Decode(encoded.WrittenMemory, 0, output, cancellationToken) == size
            && output.AsSpan().SequenceEqual(pixels);
    }

    /// <summary>The raw strip and its declared decoding options.</summary>
    /// <param name="Bytes">The raw encoded segment.</param>
    /// <param name="Compression">The TIFF compression identifier.</param>
    /// <param name="Prediction">Whether horizontal differencing is declared.</param>
    private readonly record struct EncodedStrip(ReadOnlyMemory<byte> Bytes, uint Compression, bool Prediction);

    /// <summary>The shape and packed pixels of a generated image.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Pixels">The complete RGBA8 payload.</param>
    private sealed record GeneratedImage(ImageSize Size, byte[] Pixels);
}
