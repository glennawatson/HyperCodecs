// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks BigTIFF directories and pixels through the public decoders.</summary>
public sealed class BigTiffTests
{
    /// <summary>The fixture directory beside the test assembly.</summary>
    private const string FixtureDirectory = "Fixtures";

    /// <summary>The libtiff fixture using little-endian LZW strips.</summary>
    private const string StrippedImage = "image-bigtiff-le.tif";

    /// <summary>The libtiff fixture using big-endian Deflate tiles.</summary>
    private const string TiledImage = "image-bigtiff-be.tif";

    /// <summary>Decodes a libtiff fixture through both memory and seekable-stream entry points.</summary>
    /// <param name="fileName">The fixture to open.</param>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(StrippedImage)]
    [Arguments(TiledImage)]
    public async Task Decode_LibTiffImage_MatchesReference(string fileName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, fileName);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllLinesAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected[0]);

        await using var stream = new MemoryStream(source, writable: false);
        await Assert.That(await TiffStreams.GetSizeAsync(stream, cancellationToken)).IsEqualTo(size);
        stream.Position = 0;
        output.AsSpan().Clear();
        await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected[0]);
    }

    /// <summary>Rejects a destination that overlaps the encoded TIFF.</summary>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_DestinationOverlapsSource_Throws(CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, StrippedImage);
        var fixture = await File.ReadAllBytesAsync(path, cancellationToken);
        var size = ImageDecoders.GetSize(fixture, cancellationToken);
        var shared = new byte[size.RedGreenBlueAlphaByteCount + fixture.Length];
        fixture.CopyTo(shared, 0);
        await Assert.That(() => TiffImages.Decode(shared, 0, shared.AsSpan(0, size.RedGreenBlueAlphaByteCount), cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Follows the 64-bit directory link to a second page with a different size.</summary>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_SecondBigEndianPage_MatchesReference(CancellationToken cancellationToken)
    {
        const int LaterPage = 1;
        const int PageCount = 2;
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, TiledImage);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllLinesAsync($"{path}.sha256", cancellationToken);
        await Assert.That(TiffImages.GetPageCount(source, cancellationToken)).IsEqualTo(PageCount);
        await Assert.That(() => TiffImages.GetSize(source, PageCount, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        var size = TiffImages.GetSize(source, LaterPage, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(TiffImages.Decode(source, LaterPage, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected[LaterPage]);
    }

    /// <summary>Checks packed opaque red-green-blue from both endian formats and a later directory.</summary>
    /// <param name="fileName">The libtiff fixture.</param>
    /// <param name="page">The zero-based page number.</param>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(StrippedImage, 0)]
    [Arguments(TiledImage, 1)]
    public async Task OpenRaster_LibTiffRedGreenBluePages_MatchReference(string fileName, int page, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, fileName);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllLinesAsync($"{path}.sha256", cancellationToken);
        var raster = TiffImages.OpenRaster(source, page, cancellationToken);
        var format = raster.Format;
        var redGreenBlue = new byte[raster.ByteCount];
        var redGreenBlueAlpha = new byte[raster.Size.RedGreenBlueAlphaByteCount];
        raster.Decode(redGreenBlue, cancellationToken);
        TiffRedGreenBlue8.Expand(redGreenBlue, redGreenBlueAlpha);

        await Assert.That(format).IsEqualTo(TiffRasterFormat.RedGreenBlue24);
        await Assert.That(Convert.ToHexString(SHA256.HashData(redGreenBlueAlpha))).IsEqualTo(expected[page]);
    }

    /// <summary>Rejects nonstandard offset sizes and reserved values in the BigTIFF header.</summary>
    /// <param name="wordIndex">The 16-bit header field to corrupt.</param>
    /// <param name="cancellationToken">Cancels reads and parsing.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    public async Task GetSize_InvalidBigTiffHeader_Throws(int wordIndex, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, StrippedImage);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(wordIndex * sizeof(ushort)), 1);
        await Assert.That(() => TiffImages.GetSize(source, 0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a 64-bit directory and LONG8 strip offset above 4 GiB without buffering the gap.</summary>
    /// <param name="cancellationToken">Cancels reads and decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_DirectoryAndStripAboveFourGiB_ReadsExpectedPixel(CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        await using var source = new SparseBigTiffStream();
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(await TiffStreams.DecodeAsync(source, redGreenBlueAlpha, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(redGreenBlueAlpha)).IsEqualTo("298CD3FF");
    }

    /// <summary>Reads padded luma-chroma samples and inline sample widths beyond the classic offset limit.</summary>
    /// <param name="cancellationToken">Cancels the seekable read.</param>
    /// <returns>The sparse page's pixel check.</returns>
    [Test]
    public async Task DecodeAsync_SparseLumaChromaUsesDefaultSubsampling(CancellationToken cancellationToken)
    {
        await using var source = new SparseBigTiffStream(subsampled: true);
        var redGreenBlueAlpha = new byte[ImageSize.PixelBytes];
        await Assert.That(await TiffStreams.DecodeAsync(source, redGreenBlueAlpha, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(Convert.ToHexString(redGreenBlueAlpha)).IsEqualTo("646464FF");
    }

    /// <summary>Checks that truncated or mutated BigTIFF tables stay within the supplied input.</summary>
    /// <param name="cancellationToken">Cancels fixture reads and directory parsing.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ReadPage_MutatedBigTiffDirectories_ReturnsBoundedFieldsOrInvalidData(CancellationToken cancellationToken)
    {
        const int Iterations = 256;
        const int Seed = 43_507;
        var path = Path.Combine(AppContext.BaseDirectory, FixtureDirectory, StrippedImage);
        var original = await File.ReadAllBytesAsync(path, cancellationToken);
        var buffer = new byte[original.Length];
        var random = new SeededRandom(Seed);
        var directory = TiffDirectoryReader.ReadPage(original, 0, cancellationToken);
        var accepted = 0;
        var rejected = 0;
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            original.AsSpan().CopyTo(buffer);
            var length = Mutate(buffer, directory, random);
            if (CanReadFields(buffer.AsSpan(0, length), cancellationToken))
            {
                accepted++;
            }
            else
            {
                rejected++;
            }
        }

        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Mutates the header or directory, or truncates between any two bytes.</summary>
    /// <param name="source">A fresh copy of the encoded TIFF.</param>
    /// <param name="directory">The original directory location.</param>
    /// <param name="random">The fixed-seed mutation source.</param>
    /// <returns>The modified source length.</returns>
    private static int Mutate(Span<byte> source, in TiffDirectory directory, SeededRandom random)
    {
        const int MutationKinds = 4;
        const int Truncate = 2;
        const int ChangeEntry = 3;
        switch (random.Next(MutationKinds))
        {
            case 1:
            {
                source[random.Next(TiffDirectoryReader.BigHeaderSize)] ^= 1;
                break;
            }

            case Truncate:
            {
                return random.Next(source.Length);
            }

            case ChangeEntry:
            {
                var start = directory.EntriesOffset - directory.Header.DirectoryCountSize;
                source[random.Next(start, source.Length)] ^= (byte)random.Next(1, byte.MaxValue + 1);
                break;
            }
        }

        return source.Length;
    }

    /// <summary>Parses all fields without interpreting their tag values.</summary>
    /// <param name="source">One bounded test input.</param>
    /// <param name="cancellationToken">Cancels directory parsing.</param>
    /// <returns>Whether the input contained a valid bounded directory.</returns>
    private static bool CanReadFields(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        try
        {
            var directory = TiffDirectoryReader.ReadPage(source, 0, cancellationToken);
            var header = directory.Header;
            for (var index = 0; index < directory.EntryCount; index++)
            {
                var raw = source.Slice(directory.EntriesOffset + (index * header.EntrySize), header.EntrySize);
                var entry = TiffDirectoryReader.ReadEntry(raw, header);
                _ = TiffDirectoryReader.ReadValues(source, raw, header, entry);
            }

            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
