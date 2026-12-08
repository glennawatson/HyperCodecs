// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks the TIFF Deflate tag, independent strips and RGBA8 prediction.</summary>
public sealed class TiffDeflateEncoderTests
{
    /// <summary>Checks a single strip, a partial last strip and a row that spans compression blocks.</summary>
    /// <param name="bigTiff">Whether to write a BigTIFF instead of a classic TIFF.</param>
    /// <param name="width">The number of pixels per row.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="strips">The expected strip count.</param>
    /// <param name="cancellationToken">Cancels codec operations.</param>
    /// <returns>The pending test.</returns>
    [Test]
    [Arguments(false, 1, 1, 1)]
    [Arguments(true, 1, 1, 1)]
    [Arguments(false, 513, 37, 3)]
    [Arguments(true, 513, 37, 3)]
    [Arguments(false, 24_579, 2, 2)]
    [Arguments(true, 24_579, 2, 2)]
    [Arguments(false, 8_193, 70, 70)]
    [Arguments(true, 8_193, 70, 70)]
    public async Task Encode_WritesIndependentZlibMembers(bool bigTiff, int width, int height, int strips, CancellationToken cancellationToken)
    {
        const int Seed = 981;
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        var output = Encode(pixels, size, bigTiff, cancellationToken);

        var layout = TiffPageLayout.Read(output.Span, 0, cancellationToken);
        var compression = layout.Coding.Compression;
        var predictor = layout.Samples.HorizontalPredictor;
        var segmentCount = layout.Segments;
        var independent = CheckStrips(layout, pixels, output, bigTiff, cancellationToken);
        const uint DeflateTagValue = 8;
        await Assert.That(TiffDirectoryReader.MatchesBigTiff(output.Span)).IsEqualTo(bigTiff);
        await Assert.That(compression).IsEqualTo(DeflateTagValue);
        await Assert.That(predictor).IsTrue();
        await Assert.That(segmentCount).IsEqualTo(strips);
        await Assert.That(independent).IsTrue();
    }

    /// <summary>Checks round-trip parity for generated dimensions and all red-green-blue-alpha values.</summary>
    /// <param name="bigTiff">Whether to write a BigTIFF instead of a classic TIFF.</param>
    /// <param name="cancellationToken">Cancels codec operations.</param>
    /// <returns>The pending test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_GeneratedRedGreenBlueAlpha_RoundTrips(bool bigTiff, CancellationToken cancellationToken)
    {
        const int MaximumWidth = 73;
        const int MaximumHeight = 223;
        const int Iterations = 96;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var images = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await images.SampleAsync(image => AssertRoundTripAsync(image, bigTiff, cancellationToken), seed: Seed, iter: Iterations, threads: 1);
    }

    /// <summary>Rejects undersized or oversized rasters before requesting any output span.</summary>
    /// <param name="length">The number of available source bytes.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending test.</returns>
    [Test]
    [Arguments(3)]
    [Arguments(5)]
    public async Task Encode_WrongPixelLength_LeavesWriterUnchanged(int length, CancellationToken cancellationToken)
    {
        var pixels = new byte[length];
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => TiffImages.Encode(pixels, new(1, 1), destination, TiffEncodingCompression.Deflate, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => BigTiffEncoder.EncodeDeflate(pixels, new(1, 1), destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that streaming offsets are relative to the image and that a wide row retains its previous pixel.</summary>
    /// <param name="width">The number of pixels per row.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The pending test.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(513, 37)]
    [Arguments(24_579, 2)]
    public async Task EncodeDeflateAsync_AppendsFromCurrentPositions(int width, int height, CancellationToken cancellationToken)
    {
        const int Seed = 1_777;
        const int PrefixLength = 3;
        var size = new ImageSize(width, height);
        var prefixedPixels = new byte[PrefixLength + size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(prefixedPixels);
        await using var pixels = new MemoryStream(prefixedPixels, writable: false) { Position = PrefixLength };
        await using var destination = new MemoryStream();
        await destination.WriteAsync(new byte[PrefixLength], cancellationToken);
        await BigTiffEncoder.EncodeDeflateAsync(pixels, size, destination, cancellationToken);

        var encoded = destination.GetBuffer().AsMemory(PrefixLength, (int)destination.Length - PrefixLength);
        var layout = TiffPageLayout.Read(encoded.Span, 0, cancellationToken);
        var independent = CheckStrips(layout, prefixedPixels.AsSpan(PrefixLength), encoded, bigTiff: true, cancellationToken);
        await Assert.That(independent).IsTrue();
        await Assert.That(destination.Position).IsEqualTo(destination.Length);
        await Assert.That(pixels.Position).IsEqualTo(pixels.Length);

        destination.Position = PrefixLength;
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        var decodedSize = await TiffStreams.DecodeAsync(destination, decoded, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(prefixedPixels.AsSpan(PrefixLength))).IsTrue();
    }

    /// <summary>Checks that a truncated pixel stream does not publish a finished directory.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending test.</returns>
    [Test]
    public async Task EncodeDeflateAsync_TruncatedInput_ThrowsBeforeBackfill(CancellationToken cancellationToken)
    {
        await using var pixels = new MemoryStream([0], writable: false);
        await using var destination = new MemoryStream();
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(pixels, new(1, 1), destination, cancellationToken)).Throws<EndOfStreamException>();
        await Assert.That(TiffDirectoryReader.MatchesBigTiff(destination.GetBuffer().AsSpan(0, (int)destination.Length))).IsFalse();
    }

    /// <summary>Checks that cancellation before the first block leaves the output alone.</summary>
    /// <returns>The pending test.</returns>
    [Test]
    public async Task EncodeDeflateAsync_PreCancelled_DoesNotWrite()
    {
        await using var pixels = new MemoryStream();
        await using var destination = new MemoryStream();
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(pixels, new(1, 1), destination, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(destination.Length).IsEqualTo(0L);
    }

    /// <summary>Rejects using one stream as both the input and output.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The pending test.</returns>
    [Test]
    public async Task EncodeDeflateAsync_SameStream_DoesNotOverwriteInput(CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await BigTiffEncoder.EncodeDeflateAsync(stream, new(1, 1), stream, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(stream.Length).IsEqualTo(0L);
    }

    /// <summary>Verifies one member per strip, its Adler-32 trailer and the exact predicted bytes.</summary>
    /// <param name="layout">The parsed file geometry.</param>
    /// <param name="pixels">The unmodified RGBA8 raster.</param>
    /// <param name="encoded">The BigTIFF or classic TIFF file.</param>
    /// <param name="bigTiff">Whether to check the eight-byte strip alignment.</param>
    /// <param name="cancellationToken">Cancels before decompressing each strip.</param>
    /// <returns>True if every member matches the independent predictor.</returns>
    private static bool CheckStrips(TiffPageLayout layout, ReadOnlySpan<byte> pixels, ReadOnlyMemory<byte> encoded, bool bigTiff, CancellationToken cancellationToken)
    {
        var rowBytes = layout.Geometry.Size.Width * ImageSize.PixelBytes;
        var stripBytes = rowBytes * layout.Geometry.Height;
        for (var strip = 0; strip < layout.Segments; strip++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var member = encoded[layout.GetEncodedSegmentRange(encoded.Length, strip, 0)];
            var count = Math.Min(pixels.Length, stripBytes);
            if (!CheckMember(member, pixels[..count], rowBytes) || (bigTiff && !Aligned(encoded, member)))
            {
                return false;
            }

            pixels = pixels[count..];
        }

        return pixels.IsEmpty;
    }

    /// <summary>Checks that a member starts at an eight-byte-aligned file offset.</summary>
    /// <param name="encoded">The whole file.</param>
    /// <param name="member">The bounded compressed range.</param>
    /// <returns>Whether the offset is aligned.</returns>
    private static bool Aligned(ReadOnlyMemory<byte> encoded, ReadOnlyMemory<byte> member) =>
        encoded.Span.Overlaps(member.Span, out var offset) && offset % sizeof(ulong) == 0;

    /// <summary>Inflates one member using the BCL stream and checks a scalar predictor oracle.</summary>
    /// <param name="member">The complete zlib member, excluding any alignment padding.</param>
    /// <param name="pixels">The pixels in this strip.</param>
    /// <param name="rowBytes">Bytes in one uncompressed row.</param>
    /// <returns>Whether the full predicted strip and its trailer match.</returns>
    private static bool CheckMember(ReadOnlyMemory<byte> member, ReadOnlySpan<byte> pixels, int rowBytes)
    {
        var predicted = new byte[pixels.Length];
        using var stream = new MemoryStream(member.ToArray(), writable: false);
        using var zlib = new ZLibStream(stream, CompressionMode.Decompress);
        zlib.ReadExactly(predicted);

        const uint Modulus = 65_521;
        const int AdlerShift = 16;
        uint low = 1;
        uint high = 0;
        for (var index = 0; index < predicted.Length; index++)
        {
            var previous = index % rowBytes < ImageSize.PixelBytes ? 0 : pixels[index - ImageSize.PixelBytes];
            if (predicted[index] != (byte)(pixels[index] - previous))
            {
                return false;
            }

            low = (low + predicted[index]) % Modulus;
            high = (high + low) % Modulus;
        }

        return zlib.ReadByte() == -1 && BinaryPrimitives.ReadUInt32BigEndian(member.Span[^sizeof(uint)..]) == ((high << AdlerShift) | low);
    }

    /// <summary>Encodes the pixels through the selected public writer.</summary>
    /// <param name="pixels">The packed RGBA8 source.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="bigTiff">Selects BigTIFF.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The complete file.</returns>
    private static ReadOnlyMemory<byte> Encode(ReadOnlySpan<byte> pixels, ImageSize size, bool bigTiff, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        if (bigTiff)
        {
            BigTiffEncoder.EncodeDeflate(pixels, size, destination, cancellationToken);
        }
        else
        {
            TiffImages.Encode(pixels, size, destination, TiffEncodingCompression.Deflate, cancellationToken);
        }

        return destination.WrittenMemory;
    }

    /// <summary>Checks preservation of dimensions and pixels.</summary>
    /// <param name="image">The generated image.</param>
    /// <param name="bigTiff">Selects BigTIFF.</param>
    /// <param name="cancellationToken">Cancels codec operations.</param>
    /// <returns>The pending assertion.</returns>
    private static async Task AssertRoundTripAsync(Raster image, bool bigTiff, CancellationToken cancellationToken)
    {
        var source = Encode(image.Pixels, image.Size, bigTiff, cancellationToken);
        var decoded = new byte[image.Pixels.Length];
        var size = TiffImages.Decode(source, 0, decoded, cancellationToken);
        await Assert.That(size).IsEqualTo(image.Size);
        await Assert.That(decoded.AsSpan().SequenceEqual(image.Pixels)).IsTrue();
    }

    /// <summary>A generated image in packed RGBA8 order.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Pixels">The exact raster.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
