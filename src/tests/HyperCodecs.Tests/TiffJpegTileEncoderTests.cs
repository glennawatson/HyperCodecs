// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks TIFF Technical Note 2 tile framing and explicit edge replication.</summary>
public sealed class TiffJpegTileEncoderTests
{
    /// <summary>Checks single and multiple tiles with odd edges and asymmetric tile sizes.</summary>
    /// <param name="width">The visible page width in pixels.</param>
    /// <param name="height">The visible page height in pixels.</param>
    /// <param name="tileWidth">The coded width of every JPEG tile.</param>
    /// <param name="tileHeight">The coded height of every JPEG tile.</param>
    /// <param name="sampling">The chroma spacing.</param>
    /// <param name="cancellationToken">Cancels encoding and reference comparison.</param>
    /// <returns>The layout and pixel assertions.</returns>
    [Test]
    [Arguments(3, 2, 32, 48, JpegChromaSubsampling.Yuv444)]
    [Arguments(35, 51, 16, 32, JpegChromaSubsampling.Yuv422)]
    [Arguments(35, 51, 32, 16, JpegChromaSubsampling.Yuv420)]
    public async Task EncodeJpegTiles_OddEdges_KeepFullFrameSizesAndReplicateBorders(
        int width,
        int height,
        int tileWidth,
        int tileHeight,
        JpegChromaSubsampling sampling,
        CancellationToken cancellationToken)
    {
        const int Seed = 283;
        const int Quality = 90;
        var picture = new TilePicture(new(width, height), new(tileWidth, tileHeight), Quality, Seed);
        await Assert.That(VerifyColor(picture, sampling, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that page width is independent of the individual JPEG frame limit.</summary>
    /// <param name="cancellationToken">Cancels writing or decoding the grayscale grid.</param>
    /// <returns>The classic TIFF layout and seekable decode assertions.</returns>
    [Test]
    public async Task EncodeJpegGrayTiles_WidePage_PreservesPixelsAtBothEdges(CancellationToken cancellationToken)
    {
        const int Width = 65_561;
        const int TileWidth = 512;
        const int TileHeight = 16;
        const byte MiddleGray = 104;
        const int Quality = 100;
        var size = new ImageSize(Width, 1);
        var tile = new ImageSize(TileWidth, TileHeight);
        var gray = new byte[Width];
        gray.AsSpan(0, TileWidth).Fill(MiddleGray);
        gray.AsSpan(TileWidth).Fill(byte.MaxValue);
        var encoded = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpegGrayTiles(gray, size, tile, encoded, Quality, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await using var stream = new MemoryStream(encoded.WrittenSpan.ToArray(), writable: false);
        await Assert.That(HasTileLayout(encoded.WrittenSpan, size, tile, TiffPhotometric.BlackIsZero, cancellationToken)).IsTrue();
        await Assert.That(await TiffStreams.DecodeAsync(stream, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output[0]).IsEqualTo(MiddleGray);
        await Assert.That(output[(TileWidth * ImageSize.PixelBytes) - ImageSize.PixelBytes]).IsEqualTo(MiddleGray);
        await Assert.That(output[TileWidth * ImageSize.PixelBytes]).IsEqualTo(byte.MaxValue);
        await Assert.That(output[^ImageSize.PixelBytes]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects invalid tile dimensions without appending to the destination.</summary>
    /// <param name="width">The requested tile width.</param>
    /// <param name="height">The requested tile height.</param>
    /// <param name="cancellationToken">Cancels argument validation.</param>
    /// <returns>The rejection and unchanged destination assertions.</returns>
    [Test]
    [Arguments(0, 16)]
    [Arguments(-16, 16)]
    [Arguments(16, 8)]
    [Arguments(17, 16)]
    [Arguments(65_536, 16)]
    [Arguments(16, 65_536)]
    public async Task EncodeJpegGrayTiles_InvalidTileDimensions_LeavesDestinationUntouched(int width, int height, CancellationToken cancellationToken)
    {
        const int Quality = 90;
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => TiffImages.EncodeJpegGrayTiles([0], new(1, 1), new(width, height), output, Quality, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated spatial layouts by independently padding and coding each tile.</summary>
    /// <param name="sampling">The JPEG chroma spacing.</param>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    [Arguments(JpegChromaSubsampling.Yuv444)]
    [Arguments(JpegChromaSubsampling.Yuv422)]
    [Arguments(JpegChromaSubsampling.Yuv420)]
    public void EncodeJpegTiles_GeneratedPictures_MatchPaddedStandaloneFrames(JpegChromaSubsampling sampling, CancellationToken cancellationToken)
    {
        const int MaximumEdge = 61;
        const int TileMultiple = 16;
        const int MaximumUnits = 4;
        const int MaximumQuality = 100;
        const int Cases = 70;
        var tileEdges = Gen.Int[1, MaximumUnits].Select(static units => units * TileMultiple);
        var tiles = Gen.Select(tileEdges, tileEdges, static (width, height) => new ImageSize(width, height));
        var sizes = Gen.Select(Gen.Int[1, MaximumEdge], Gen.Int[1, MaximumEdge], static (width, height) => new ImageSize(width, height));
        Gen.Select(sizes, tiles, Gen.Int[1, MaximumQuality], Gen.Int, static (size, tile, quality, seed) => new TilePicture(size, tile, quality, seed))
            .Sample(picture => VerifyColor(picture, sampling, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Validates directory fields and compares decoded pixels to independent tile inputs.</summary>
    /// <param name="picture">The visible and stored dimensions, quality and source seed.</param>
    /// <param name="sampling">The encoded chroma spacing.</param>
    /// <param name="cancellationToken">Cancels encoding and comparison.</param>
    /// <returns>Whether the layout and visible samples match.</returns>
    private static bool VerifyColor(TilePicture picture, JpegChromaSubsampling sampling, CancellationToken cancellationToken)
    {
        var (size, tile, quality, seed) = picture;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(pixels);
        var writer = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpegTiles(pixels, size, tile, writer, quality, sampling, cancellationToken);
        var decoded = new byte[pixels.Length];
        return HasTileLayout(writer.WrittenSpan, size, tile, TiffPhotometric.LumaChroma, cancellationToken)
            && TiffImages.Decode(writer.WrittenMemory, 0, decoded, cancellationToken) == size
            && MatchesStandalone(picture, sampling, pixels, decoded, cancellationToken);
    }

    /// <summary>Checks tile-only image file directory fields, shared tables and each independently coded SOF0 frame.</summary>
    /// <param name="file">The encoded classic TIFF.</param>
    /// <param name="size">The visible page dimensions.</param>
    /// <param name="tile">The stored dimensions of every tile.</param>
    /// <param name="photometric">The native file color representation.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>Whether the verified tile layout matches the declarations.</returns>
    private static bool HasTileLayout(ReadOnlySpan<byte> file, ImageSize size, ImageSize tile, TiffPhotometric photometric, CancellationToken cancellationToken)
    {
        var page = TiffDirectoryReader.ReadPage(file, 0, cancellationToken);
        var fields = new TiffPageFields(file, page, cancellationToken);
        var offsets = fields.Integers(TiffTag.TileOffsets);
        var lengths = fields.Integers(TiffTag.TileByteCounts);
        var count = (((size.Width - 1) / tile.Width) + 1) * (((size.Height - 1) / tile.Height) + 1);
        var headersMatch = fields.Scalar(TiffTag.TileWidth, 0) == (uint)tile.Width && fields.Scalar(TiffTag.TileHeight, 0) == (uint)tile.Height;
        var profilesMatch = fields.Scalar(TiffTag.Compression, 0) == TiffCompression.Jpeg && fields.Scalar(TiffTag.Photometric, 0) == (uint)photometric;
        var stripFields = fields.Integers(TiffTag.StripOffsets).Count + fields.Integers(TiffTag.StripByteCounts).Count + fields.Integers(TiffTag.RowsPerStrip).Count;
        return headersMatch && profilesMatch && stripFields == 0 && offsets.Count == count && lengths.Count == count
            && TiffJpegEncoderTests.HasSharedTables(fields.RawValues(TiffTag.JpegTables, TiffFieldType.Undefined))
            && AllFramesMatch(file, tile, offsets, lengths, cancellationToken);
    }

    /// <summary>Checks raster tile order and exclusion of alignment padding from the JPEG stream.</summary>
    /// <param name="file">The encoded file.</param>
    /// <param name="tile">The stored dimensions of every tile.</param>
    /// <param name="offsets">The TIFF offsets in raster tile order.</param>
    /// <param name="lengths">The TIFF tile byte counts.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the segments have the expected alignment and framing.</returns>
    private static bool AllFramesMatch(ReadOnlySpan<byte> file, ImageSize tile, TiffIntegerField offsets, TiffIntegerField lengths, CancellationToken cancellationToken)
    {
        var previousEnd = 0;
        for (var index = 0; index < offsets.Count; index++)
        {
            var start = (int)offsets.Get(index);
            var length = (int)lengths.Get(index);
            if ((start & 1) != 0 || start < previousEnd || !TiffJpegEncoderTests.IsAbbreviated(file.Slice(start, length), tile, cancellationToken))
            {
                return false;
            }

            previousEnd = start + length;
        }

        return true;
    }

    /// <summary>Checks each visible tile against a separately padded, encoded and decoded standalone JPEG.</summary>
    /// <param name="picture">The page layout and encoding quality.</param>
    /// <param name="sampling">The chroma spacing.</param>
    /// <param name="pixels">The original visible red-green-blue-alpha bytes.</param>
    /// <param name="decoded">The decoded TIFF raster.</param>
    /// <param name="cancellationToken">Cancels reference coding.</param>
    /// <returns>Whether every visible tile pixel matches.</returns>
    private static bool MatchesStandalone(TilePicture picture, JpegChromaSubsampling sampling, ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> decoded, CancellationToken cancellationToken)
    {
        var (size, tile, quality, _) = picture;
        var padded = new byte[tile.RedGreenBlueAlphaByteCount];
        var reference = new byte[padded.Length];
        var jpeg = new ArrayBufferWriter<byte>();
        for (var y = 0; y < size.Height; y += tile.Height)
        {
            for (var x = 0; x < size.Width; x += tile.Width)
            {
                PadTile(pixels, size, new(x, y), tile, padded);
                jpeg.ResetWrittenCount();
                JpegEncoder.Encode(padded, tile, quality, sampling, jpeg, cancellationToken);
                if (ImageDecoders.Decode(jpeg.WrittenMemory, reference, cancellationToken) != tile || !MatchesVisible(decoded, size, new(x, y), tile, reference))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Builds a separate padded tile by repeating the last visible row and column.</summary>
    /// <param name="pixels">The visible red-green-blue-alpha source.</param>
    /// <param name="size">The source size.</param>
    /// <param name="origin">The tile origin.</param>
    /// <param name="tile">The stored tile dimensions.</param>
    /// <param name="padded">The standalone JPEG input.</param>
    private static void PadTile(ReadOnlySpan<byte> pixels, ImageSize size, TileOrigin origin, ImageSize tile, Span<byte> padded)
    {
        for (var y = 0; y < tile.Height; y++)
        {
            var row = Math.Min(origin.Y + y, size.Height - 1);
            for (var x = 0; x < tile.Width; x++)
            {
                var column = Math.Min(origin.X + x, size.Width - 1);
                var start = ((row * size.Width) + column) * ImageSize.PixelBytes;
                pixels.Slice(start, ImageSize.PixelBytes).CopyTo(padded[(((y * tile.Width) + x) * ImageSize.PixelBytes)..]);
            }
        }
    }

    /// <summary>Compares the visible part of the reference tile with its location in the page.</summary>
    /// <param name="decoded">The decoded TIFF page.</param>
    /// <param name="size">The page dimensions.</param>
    /// <param name="origin">The tile origin.</param>
    /// <param name="tile">The stored tile dimensions.</param>
    /// <param name="reference">The standalone JPEG output.</param>
    /// <returns>Whether the visible overlap matches.</returns>
    private static bool MatchesVisible(ReadOnlySpan<byte> decoded, ImageSize size, TileOrigin origin, ImageSize tile, ReadOnlySpan<byte> reference)
    {
        var visibleBytes = Math.Min(tile.Width, size.Width - origin.X) * ImageSize.PixelBytes;
        var visibleRows = Math.Min(tile.Height, size.Height - origin.Y);
        for (var y = 0; y < visibleRows; y++)
        {
            var start = (((origin.Y + y) * size.Width) + origin.X) * ImageSize.PixelBytes;
            if (!decoded.Slice(start, visibleBytes).SequenceEqual(reference.Slice(y * tile.Width * ImageSize.PixelBytes, visibleBytes)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Holds the parameters for a reference picture.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Tile">The JPEG frame dimensions.</param>
    /// <param name="Quality">The quantisation profile.</param>
    /// <param name="Seed">The source color seed.</param>
    private readonly record struct TilePicture(ImageSize Size, ImageSize Tile, int Quality, int Seed);

    /// <summary>The first visible sample of a tile in the page.</summary>
    /// <param name="X">The sample column.</param>
    /// <param name="Y">The sample row.</param>
    private readonly record struct TileOrigin(int X, int Y);
}
