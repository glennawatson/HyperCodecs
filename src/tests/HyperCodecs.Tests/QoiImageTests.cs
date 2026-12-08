// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks QOI decoding through the still image entry points.</summary>
public sealed class QoiImageTests
{
    /// <summary>The header length before the first pixel chunk.</summary>
    private const int HeaderLength = 14;

    /// <summary>The number of bytes in a QOI end marker.</summary>
    private const int EndMarkerLength = sizeof(ulong);

    /// <summary>The byte offset of the width in a QOI header.</summary>
    private const int WidthOffset = sizeof(uint);

    /// <summary>The byte offset of the height in a QOI header.</summary>
    private const int HeightOffset = WidthOffset + sizeof(uint);

    /// <summary>The byte offset of the channel count in a QOI header.</summary>
    private const int ChannelsOffset = HeightOffset + sizeof(uint);

    /// <summary>The RGBA byte count and the fixture channel count.</summary>
    private const int PixelBytes = 4;

    /// <summary>The number of inputs in each deterministic fuzz run.</summary>
    private const int FuzzCount = 64;

    /// <summary>The width of generated fuzz images.</summary>
    private const int FuzzWidth = 17;

    /// <summary>The height of generated fuzz images.</summary>
    private const int FuzzHeight = 9;

    /// <summary>The fixed nonzero starting state of the test generator.</summary>
    private const uint FuzzSeed = 0x4A5D8301;

    /// <summary>The first left shift in the xorshift32 test generator.</summary>
    private const int FirstFuzzShift = 13;

    /// <summary>The right shift in the xorshift32 test generator.</summary>
    private const int SecondFuzzShift = 17;

    /// <summary>The second left shift in the xorshift32 test generator.</summary>
    private const int ThirdFuzzShift = 5;

    /// <summary>The longest QOI chunk, a literal with its tag.</summary>
    private const int MaximumChunkLength = PixelBytes + 1;

    /// <summary>The longest QOI run.</summary>
    private const int MaximumRun = 62;

    /// <summary>The complete RGBA tag.</summary>
    private const byte LiteralTag = 0xFF;

    /// <summary>The first run tag.</summary>
    private const byte RunTag = 0xC0;

    /// <summary>The byte outside the pixel region that the decoder must not change.</summary>
    private const byte UnwrittenByte = 0xA5;

    /// <summary>Verifies the dimensions and exact RGBA output against FFmpeg QOI encodings.</summary>
    /// <param name="name">The FFmpeg-encoded fixture.</param>
    /// <param name="width">The independent image width.</param>
    /// <param name="height">The independent image height.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-qoi-rgb.qoi", 257, 193)]
    [Arguments("image-qoi-rgba.qoi", 16, 8)]
    public async Task Decode_IndependentImage_MatchesRedGreenBlueAlphaHash(string name, int width, int height, CancellationToken cancellationToken)
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var source = await File.ReadAllBytesAsync(fixture, cancellationToken);
        var expectedHash = await File.ReadAllTextAsync($"{fixture}.sha256", cancellationToken);
        var expected = new ImageSize(width, height);
        var output = new byte[expected.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(expected);
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(expected);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expectedHash.Trim());
    }

    /// <summary>Verifies every chunk type, independent wraparound, and runs spanning rows.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_AllChunkTypes_WritesExactPixels(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const int Height = 4;

        // The RGB literal must not replace the earlier RGBA pixel in index slot 0x2E.
        var source = MakeImage(Width, Height, [0xC0, 0x4B, 0x9D, 0xF0, 0xC1, 0xFF, 0x11, 0x22, 0x33, 0x44, 0xFE, 0x91, 0xA2, 0xB4, 0x2E]);
        ReadOnlySpan<byte> expected =
        [
            0x00, 0x00, 0x00, 0xFF,
            0xFE, 0x00, 0x01, 0xFF,
            0x02, 0xFD, 0xF6, 0xFF,
            0x02, 0xFD, 0xF6, 0xFF,
            0x02, 0xFD, 0xF6, 0xFF,
            0x11, 0x22, 0x33, 0x44,
            0x91, 0xA2, 0xB4, 0x44,
            0x11, 0x22, 0x33, 0x44
        ];
        var destination = new byte[expected.Length + 1];
        var size = ImageDecoders.Decode(source, destination.AsSpan(1), cancellationToken);
        await Assert.That(destination.AsSpan(1).SequenceEqual(expected)).IsTrue();
        await Assert.That(size).IsEqualTo(new(Width, Height));
        await Assert.That(destination[0]).IsEqualTo((byte)0);
    }

    /// <summary>Verifies the zero-filled index and that the first run adds opaque black to it.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InitialRunAndIndex_UsesInitialPixelAndZeroFilledSlots(CancellationToken cancellationToken)
    {
        const int Width = 3;
        var source = MakeImage(Width, 1, [0xC0, 0x00, 0x35]);
        ReadOnlySpan<byte> expected = [0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF];
        var destination = new byte[expected.Length];
        _ = ImageDecoders.Decode(source, destination, cancellationToken);
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that the longest legal run ends exactly at the last pixel.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MaximumRun_FillsImage(CancellationToken cancellationToken)
    {
        const int Width = 31;
        const int Height = 2;
        var source = MakeImage(Width, Height, [0xFD]);
        var size = new ImageSize(Width, Height);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        byte[] expected = [0x00, 0x00, 0x00, 0xFF];
        _ = ImageDecoders.Decode(source, actual, cancellationToken);
        for (var offset = 0; offset < actual.Length; offset += PixelBytes)
        {
            await Assert.That(actual.AsSpan(offset, PixelBytes).SequenceEqual(expected)).IsTrue();
        }
    }

    /// <summary>Verifies that dimensions are available without the pixel chunks or end marker.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_HeaderOnly_ReturnsDimensions(CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 5;
        var source = MakeImage(Width, Height, []);
        source[HeaderLength - 1] = 1;
        await Assert.That(ImageDecoders.GetSize(source.AsSpan(0, HeaderLength), cancellationToken)).IsEqualTo(new(Width, Height));
    }

    /// <summary>Rejects truncated headers, invalid channel metadata and dimensions that cannot fit in an RGBA span.</summary>
    /// <param name="hexadecimal">The malformed header in hexadecimal.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("716F6966")]
    [Arguments("716F696600000000000000010400")]
    [Arguments("716F696600000001000000000400")]
    [Arguments("716F696680000000000000010400")]
    [Arguments("716F696600000001FFFFFFFF0400")]
    [Arguments("716F696600010000000100000400")]
    [Arguments("716F696600000001000000010200")]
    [Arguments("716F696600000001000000010402")]
    public async Task GetSize_InvalidHeader_ThrowsInvalidDataException(string hexadecimal, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hexadecimal);
        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects missing, truncated or excess chunks even when a valid end marker follows.</summary>
    /// <param name="hexadecimal">The invalid sequence of chunks in hexadecimal.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("FE0102")]
    [Arguments("FF010203")]
    [Arguments("9D")]
    [Arguments("C1")]
    [Arguments("C0C0")]
    public async Task Decode_InvalidChunks_ThrowsInvalidDataException(string hexadecimal, CancellationToken cancellationToken)
    {
        var source = MakeImage(1, 1, Convert.FromHexString(hexadecimal));
        await Assert.That(() => ImageDecoders.Decode(source, new byte[PixelBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Verifies the fixed end marker is required even after the last pixel.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidMarker_ThrowsInvalidDataException(CancellationToken cancellationToken)
    {
        var source = MakeImage(1, 1, [0xC0]);
        source[^1] = 0;
        await Assert.That(() => ImageDecoders.Decode(source, new byte[PixelBytes], cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Decode(source.AsMemory(0, HeaderLength + 1), new byte[PixelBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Verifies that decode rejects caller buffers that cannot hold the declared pixels.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortDestination_ThrowsArgumentOutOfRangeException(CancellationToken cancellationToken)
    {
        var source = MakeImage(1, 1, [0xC0]);
        var destination = new byte[PixelBytes - 1];
        await Assert.That(() => ImageDecoders.Decode(source, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that cancellation is checked before reading the image.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CanceledToken_ThrowsOperationCanceledException()
    {
        var source = MakeImage(1, 1, [0xC0]);
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => ImageDecoders.Decode(source, new byte[PixelBytes], cancellationToken)).Throws<OperationCanceledException>();
    }

    /// <summary>Verifies exact reconstruction of seeded literal pixels interleaved with runs of varying lengths.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SeededRunsAndLiterals_MatchesPixels(CancellationToken cancellationToken)
    {
        var size = new ImageSize(FuzzWidth, FuzzHeight);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[expected.Length + 1];
        var state = FuzzSeed;
        for (var test = 0; test < FuzzCount; test++)
        {
            var chunks = MakeFuzzChunks(expected, ref state, cancellationToken);
            var source = MakeImage(FuzzWidth, FuzzHeight, chunks);
            actual[^1] = UnwrittenByte;
            var decoded = ImageDecoders.Decode(source, actual, cancellationToken);

            await Assert.That(decoded).IsEqualTo(size);
            await Assert.That(actual.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
            await Assert.That(actual[^1]).IsEqualTo(UnwrittenByte);
        }
    }

    /// <summary>Verifies bounded arbitrary chunks either decode in place or are rejected as invalid data.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SeededArbitraryChunks_StaysInsidePixelBuffer(CancellationToken cancellationToken)
    {
        const int MaximumPayload = FuzzWidth * FuzzHeight * MaximumChunkLength;
        var size = new ImageSize(FuzzWidth, FuzzHeight);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
        var chunks = new byte[MaximumPayload];
        var state = FuzzSeed;
        var invalidCount = 0;
        for (var test = 0; test < FuzzCount; test++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = (int)(NextFuzzValue(ref state) % (MaximumPayload + 1));
            var payload = chunks.AsSpan(0, length);
            FillFuzzBytes(payload, ref state);
            var source = MakeImage(FuzzWidth, FuzzHeight, payload);
            pixels[^1] = UnwrittenByte;
            try
            {
                _ = ImageDecoders.Decode(source, pixels, cancellationToken);
            }
            catch (InvalidDataException)
            {
                invalidCount++;
            }

            await Assert.That(pixels[^1]).IsEqualTo(UnwrittenByte);
        }

        await Assert.That(invalidCount).IsGreaterThan(0);
    }

    /// <summary>Generates complete RGBA literals and repeats while constructing the uncompressed output.</summary>
    /// <param name="pixels">The entire expected image, initially unwritten.</param>
    /// <param name="state">The test generator state.</param>
    /// <param name="cancellationToken">Cancels input generation.</param>
    /// <returns>The encoded chunks without a header or end marker.</returns>
    private static byte[] MakeFuzzChunks(Span<byte> pixels, ref uint state, CancellationToken cancellationToken)
    {
        var chunks = new List<byte>();
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pixel = pixels[..PixelBytes];
            FillFuzzBytes(pixel, ref state);
            chunks.Add(LiteralTag);
            foreach (var channel in pixel)
            {
                chunks.Add(channel);
            }

            pixels = pixels[PixelBytes..];
            var limit = (uint)Math.Min(MaximumRun, pixels.Length / PixelBytes);
            var repeats = (int)(NextFuzzValue(ref state) % (limit + 1));
            pixels = RepeatFuzzPixel(chunks, pixels, pixel, repeats);
        }

        return [.. chunks];
    }

    /// <summary>Encodes a QOI run and appends its output to the expected pixel span.</summary>
    /// <param name="chunks">The chunks written before the run.</param>
    /// <param name="pixels">The unwritten output pixels.</param>
    /// <param name="pixel">The preceding pixel.</param>
    /// <param name="repeats">The number of times to repeat the pixel.</param>
    /// <returns>The part of the expected output after the run.</returns>
    private static Span<byte> RepeatFuzzPixel(List<byte> chunks, Span<byte> pixels, scoped ReadOnlySpan<byte> pixel, int repeats)
    {
        if (repeats != 0)
        {
            chunks.Add((byte)(RunTag + repeats - 1));
        }

        for (var index = 0; index < repeats; index++)
        {
            pixel.CopyTo(pixels);
            pixels = pixels[PixelBytes..];
        }

        return pixels;
    }

    /// <summary>Fills a bounded test span with deterministic bytes.</summary>
    /// <param name="bytes">The test buffer to fill.</param>
    /// <param name="state">The test generator state.</param>
    private static void FillFuzzBytes(Span<byte> bytes, ref uint state)
    {
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = unchecked((byte)NextFuzzValue(ref state));
        }
    }

    /// <summary>Returns the next value in a deterministic xorshift32 sequence.</summary>
    /// <param name="state">The nonzero sequence state.</param>
    /// <returns>The next value.</returns>
    private static uint NextFuzzValue(ref uint state)
    {
        state ^= state << FirstFuzzShift;
        state ^= state >> SecondFuzzShift;
        state ^= state << ThirdFuzzShift;
        return state;
    }

    /// <summary>Builds a QOI stream around separately specified pixel chunks.</summary>
    /// <param name="width">The declared width.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="chunks">The encoded pixel chunks.</param>
    /// <returns>A QOI stream with an otherwise valid header and end marker.</returns>
    private static byte[] MakeImage(uint width, uint height, ReadOnlySpan<byte> chunks)
    {
        var image = new byte[HeaderLength + chunks.Length + EndMarkerLength];
        "qoif"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(WidthOffset), width);
        BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(HeightOffset), height);
        image[ChannelsOffset] = PixelBytes;
        chunks.CopyTo(image.AsSpan(HeaderLength));
        image[^1] = 1;
        return image;
    }
}
