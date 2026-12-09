// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks BigTIFF JPEG index backfills and abbreviated frame geometry.</summary>
public sealed class BigTiffJpegEncoderTests
{
    /// <summary>Checks gray and color strips and tiles, including more than one index batch.</summary>
    /// <param name="tiled">Whether to write tiles rather than strips.</param>
    /// <param name="gray">Whether the input contains a single channel.</param>
    /// <param name="sampling">The JPEG chroma spacing for color.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The layout and pixel checks.</returns>
    [Test]
    [Arguments(false, true, JpegChromaSubsampling.Yuv444)]
    [Arguments(false, false, JpegChromaSubsampling.Yuv420)]
    [Arguments(true, true, JpegChromaSubsampling.Yuv444)]
    [Arguments(true, false, JpegChromaSubsampling.Yuv422)]
    public async Task EncodeJpeg_MultipleSegments_MatchesClassicTiff(
        bool tiled,
        bool gray,
        JpegChromaSubsampling sampling,
        CancellationToken cancellationToken)
    {
        const int Width = 513;
        const int Height = 257;
        const int Edge = 16;
        const int Seed = 197;
        var picture = new Picture(new(Width, Height), tiled ? new(Edge, Edge) : null, gray, sampling, JpegEncoderTables.DefaultQuality, Seed);
        await Assert.That(await CheckAsync(picture, cancellationToken)).IsTrue();
    }

    /// <summary>Checks a short read leaves the directory unpublished.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The failure and header assertions.</returns>
    [Test]
    public async Task EncodeJpegGray_TruncatedSource_DoesNotPublishHeader(CancellationToken cancellationToken)
    {
        const int Height = 2;
        await using var input = new MemoryStream([0]);
        await using var output = new MemoryStream();
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegGrayAsync(input, new(1, Height), output, JpegEncoderTables.DefaultQuality, cancellationToken))
            .Throws<EndOfStreamException>();
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Checks that reading a single tile column never queries the pixel stream position.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The decoded pixel assertion.</returns>
    [Test]
    public async Task EncodeJpegGrayTiles_OneColumn_AcceptsForwardOnlyPixels(CancellationToken cancellationToken)
    {
        const int TileEdge = 16;
        await using var input = new BigTiffEncoderTestsSequentialPixelStream([byte.MaxValue]);
        await using var output = new MemoryStream();
        var size = new ImageSize(1, 1);
        await BigTiffEncoder.EncodeJpegGrayTilesAsync(input, size, new(TileEdge, TileEdge), output, JpegEncoderTables.DefaultQuality, cancellationToken);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(TiffImages.Decode(output.GetBuffer().AsMemory(0, (int)output.Length), 0, redGreenBlueAlpha, cancellationToken)).IsEqualTo(size);
        await Assert.That(redGreenBlueAlpha.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Checks that an unseekable multi-column source is rejected before any output is written.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The validation and unchanged destination assertions.</returns>
    [Test]
    public async Task EncodeJpegGrayTiles_MultipleColumns_RejectsForwardOnlyPixels(CancellationToken cancellationToken)
    {
        const int TileEdge = 16;
        await using var input = new BigTiffEncoderTestsSequentialPixelStream([]);
        await using var output = new MemoryStream();
        var size = new ImageSize(TileEdge + 1, 1);
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegGrayTilesAsync(input, size, new(TileEdge, TileEdge), output, JpegEncoderTables.DefaultQuality, cancellationToken))
            .Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Checks that the pixel stream cannot also be the output.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>The rejection and unchanged position assertions.</returns>
    [Test]
    public async Task EncodeAsync_SameStream_RejectsInPlaceWrite(CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        var size = new ImageSize(1, 1);
        await Assert.That(async () => await BigTiffEncoder.EncodeAsync(stream, size, stream, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(async () => await BigTiffEncoder.EncodeJpegGrayAsync(stream, size, stream, JpegEncoderTables.DefaultQuality, cancellationToken))
            .Throws<ArgumentException>();
        await Assert.That(stream.Position).IsEqualTo(0);
    }

    /// <summary>Checks that large table positions are not narrowed to 32 bits.</summary>
    /// <param name="cancellationToken">Cancels reading the directory.</param>
    /// <returns>The wide table position assertions.</returns>
    [Test]
    public async Task WriteDirectory_LargeTileGrid_Uses64BitTablePositions(CancellationToken cancellationToken)
    {
        const int PageEdge = 524_288;
        const int TileEdge = 16;
        var layout = new BigTiffJpegDirectory(new(new(PageEdge, PageEdge), TileEdge, TileEdge, true), JpegEncoderSampling.Gray);
        var bytes = new byte[layout.JpegTablesOffset];
        layout.Write(bytes, 0);
        var page = TiffDirectoryReader.ReadPage(bytes, 0, cancellationToken);
        var lengths = FindEntry(bytes, page, TiffTag.TileByteCounts);
        await Assert.That(lengths.FieldType).IsEqualTo(TiffFieldType.Long8);
        await Assert.That(lengths.Count).IsEqualTo((ulong)layout.Count);
        await Assert.That(lengths.ValueOrOffset).IsEqualTo((ulong)layout.LengthTable);
        await Assert.That(lengths.ValueOrOffset).IsGreaterThan((ulong)uint.MaxValue);
    }

    /// <summary>Checks generated image sizes, sampling, tile edges and custom quantisers.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    /// <returns>The generated round trips.</returns>
    [Test]
    public async Task EncodeJpeg_GeneratedPictures_MatchClassicTiff(CancellationToken cancellationToken)
    {
        const int MaximumEdge = 51;
        const int TileMultiple = 16;
        const int MaximumUnits = 4;
        const int Cases = 72;
        var edge = Gen.Int[1, MaximumEdge];
        var tileEdge = Gen.Int[1, MaximumUnits].Select(static units => units * TileMultiple);
        var size = Gen.Select(edge, edge, static (width, height) => new ImageSize(width, height));
        var tile = Gen.Select(tileEdge, tileEdge, Gen.Bool, static (width, height, tiled) => tiled ? new ImageSize(width, height) : (ImageSize?)null);
        var sampling = Gen.OneOf(Gen.Const(JpegChromaSubsampling.Yuv444), Gen.Const(JpegChromaSubsampling.Yuv422), Gen.Const(JpegChromaSubsampling.Yuv420));
        var profile = Gen.Select(Gen.Bool, sampling, Gen.Int[1, JpegEncoderTables.MaximumQuality], static (gray, chroma, quality) => new Profile(gray, chroma, quality));
        var pictures = Gen.Select(size, tile, profile, Gen.Int, static (image, tiles, jpeg, seed) => new Picture(image, tiles, jpeg.Gray, jpeg.Sampling, jpeg.Quality, seed));
        await pictures.SampleAsync(picture => CheckAsync(picture, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Compares the BigTIFF output and both decode entry points with a classic TIFF reference.</summary>
    /// <param name="picture">The source layout and JPEG options.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the streams, layout and decoded pixels agree.</returns>
    private static async Task<bool> CheckAsync(Picture picture, CancellationToken cancellationToken)
    {
        var size = picture.Size;
        var source = new byte[1 + (picture.Gray ? size.Width * size.Height : size.RedGreenBlueAlphaByteCount)];
        new SeededRandom(picture.Seed).NextBytes(source);
        await using var input = new MemoryStream(source, writable: false);
        await using var output = new MemoryStream();
        input.Position = 1;
        output.WriteByte(byte.MaxValue);
        await WriteBigAsync(input, output, picture, cancellationToken);

        var file = output.GetBuffer().AsMemory(1, (int)output.Length - 1);
        var classic = new ArrayBufferWriter<byte>();
        WriteClassic(source.AsSpan(1), classic, picture, cancellationToken);
        var reference = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = new byte[reference.Length];
        var positionsMatch = output.Position == output.Length && input.Position == input.Length && output.GetBuffer()[0] == byte.MaxValue;
        output.Position = 1;
        if (!positionsMatch || !HasLayout(file.Span, picture, cancellationToken)
            || TiffImages.Decode(classic.WrittenMemory, 0, reference, cancellationToken) != size
            || TiffImages.Decode(file, 0, decoded, cancellationToken) != size || !decoded.AsSpan().SequenceEqual(reference))
        {
            return false;
        }

        decoded.AsSpan().Clear();
        return await TiffStreams.DecodeAsync(output, decoded, cancellationToken) == size && decoded.AsSpan().SequenceEqual(reference);
    }

    /// <summary>Selects the public BigTIFF writer matching the picture.</summary>
    /// <param name="input">The source at the first visible pixel.</param>
    /// <param name="output">The output at the BigTIFF header.</param>
    /// <param name="picture">The page and compression options.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The ongoing write.</returns>
    private static ValueTask WriteBigAsync(Stream input, Stream output, in Picture picture, CancellationToken cancellationToken)
    {
        var (size, tile, gray, sampling, quality, _) = picture;
        if (tile is { } shape)
        {
            return gray
                ? BigTiffEncoder.EncodeJpegGrayTilesAsync(input, size, shape, output, quality, cancellationToken)
                : BigTiffEncoder.EncodeJpegTilesAsync(input, size, shape, output, quality, sampling, cancellationToken);
        }

        return gray
            ? BigTiffEncoder.EncodeJpegGrayAsync(input, size, output, quality, cancellationToken)
            : BigTiffEncoder.EncodeJpegAsync(input, size, output, quality, sampling, cancellationToken);
    }

    /// <summary>Writes the same raster and JPEG settings using classic TIFF fields.</summary>
    /// <param name="input">Only the packed visible pixels.</param>
    /// <param name="output">The output buffer.</param>
    /// <param name="picture">The page and compression options.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    private static void WriteClassic(ReadOnlySpan<byte> input, ArrayBufferWriter<byte> output, in Picture picture, CancellationToken cancellationToken)
    {
        var (size, tile, gray, sampling, quality, _) = picture;
        if (tile is { } shape)
        {
            if (gray)
            {
                TiffImages.EncodeJpegGrayTiles(input, size, shape, output, quality, cancellationToken);
            }
            else
            {
                TiffImages.EncodeJpegTiles(input, size, shape, output, quality, sampling, cancellationToken);
            }

            return;
        }

        if (gray)
        {
            TiffImages.EncodeJpegGray(input, size, output, quality, cancellationToken);
        }
        else
        {
            TiffImages.EncodeJpeg(input, size, output, quality, sampling, cancellationToken);
        }
    }

    /// <summary>Checks field widths, attached JPEG tables and raster-order frames.</summary>
    /// <param name="file">The generated image bytes.</param>
    /// <param name="picture">The expected raster and options.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the directory and abbreviated frames agree.</returns>
    private static bool HasLayout(ReadOnlySpan<byte> file, in Picture picture, CancellationToken cancellationToken)
    {
        var page = TiffDirectoryReader.ReadPage(file, 0, cancellationToken);
        var fields = new TiffPageFields(file, page, cancellationToken);
        var geometry = TiffGeometry.Read(fields, picture.Size);
        var tile = picture.Tile is not null;
        var offsetsTag = tile ? TiffTag.TileOffsets : TiffTag.StripOffsets;
        var lengthsTag = tile ? TiffTag.TileByteCounts : TiffTag.StripByteCounts;
        var tables = FindEntry(file, page, TiffTag.JpegTables);
        return page.Header.IsBigTiff && page.NextOffset == 0 && geometry.Tiled == tile
            && FindEntry(file, page, offsetsTag).FieldType == TiffFieldType.Long8
            && FindEntry(file, page, lengthsTag).FieldType == TiffFieldType.Long8
            && tables.ValueOrOffset % sizeof(ulong) == 0
            && TiffJpegEncoderTests.HasSharedTables(fields.RawValues(TiffTag.JpegTables, TiffFieldType.Undefined))
            && CheckFrames(file, geometry, fields.Integers(offsetsTag), fields.Integers(lengthsTag), cancellationToken);
    }

    /// <summary>Checks that every segment starts on an eight-byte boundary and ends at its JPEG EOI.</summary>
    /// <param name="file">The generated file.</param>
    /// <param name="geometry">The declared spatial layout.</param>
    /// <param name="offsets">The decoded offset field.</param>
    /// <param name="lengths">The decoded byte-count field.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the segment ranges are aligned and complete.</returns>
    private static bool CheckFrames(ReadOnlySpan<byte> file, in TiffGeometry geometry, TiffIntegerField offsets, TiffIntegerField lengths, CancellationToken cancellationToken)
    {
        if (offsets.Count != geometry.Across * geometry.Down || lengths.Count != offsets.Count)
        {
            return false;
        }

        var previousEnd = 0;
        for (var index = 0; index < offsets.Count; index++)
        {
            var start = (int)offsets.Get(index);
            var length = (int)lengths.Get(index);
            var rectangle = geometry.Place(index);
            if (start % sizeof(ulong) != 0 || start < previousEnd
                || !TiffJpegEncoderTests.IsAbbreviated(file.Slice(start, length), new(geometry.Width, rectangle.StoredRows), cancellationToken))
            {
                return false;
            }

            previousEnd = start + length;
        }

        return previousEnd == file.Length;
    }

    /// <summary>Reads an entry without resolving its out-of-line data.</summary>
    /// <param name="file">The encoded header and directory.</param>
    /// <param name="page">The parsed directory.</param>
    /// <param name="tag">The entry to find.</param>
    /// <returns>The matching entry, or the default when absent.</returns>
    private static TiffDirectoryEntry FindEntry(ReadOnlySpan<byte> file, in TiffDirectory page, TiffTag tag)
    {
        var width = page.Header.EntrySize;
        var entries = file[page.EntriesOffset..];
        for (var index = 0; index < page.EntryCount; index++)
        {
            var field = TiffDirectoryReader.ReadEntry(entries.Slice(index * width, width), page.Header);
            if (field.Tag == (ushort)tag)
            {
                return field;
            }
        }

        return default;
    }

    /// <summary>A generated compression profile.</summary>
    /// <param name="Gray">Whether to encode grayscale.</param>
    /// <param name="Sampling">The color chroma spacing.</param>
    /// <param name="Quality">The quantisation quality.</param>
    private readonly record struct Profile(bool Gray, JpegChromaSubsampling Sampling, int Quality);

    /// <summary>Settings for one generated image.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Tile">The tile dimensions, or null for strips.</param>
    /// <param name="Gray">Whether to encode grayscale.</param>
    /// <param name="Sampling">The color chroma spacing.</param>
    /// <param name="Quality">The quantisation quality.</param>
    /// <param name="Seed">The deterministic pixel seed.</param>
    private readonly record struct Picture(ImageSize Size, ImageSize? Tile, bool Gray, JpegChromaSubsampling Sampling, int Quality, int Seed);
}
