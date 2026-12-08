// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks that JPEG tiles and nonfinal strips must hold whole coding units.</summary>
public sealed class TiffJpegAlignmentTests
{
    /// <summary>The TileWidth tag.</summary>
    private const ushort TileWidth = 322;

    /// <summary>The TileLength tag.</summary>
    private const ushort TileLength = 323;

    /// <summary>The TileOffsets tag.</summary>
    private const ushort TileOffsets = 324;

    /// <summary>The TileByteCounts tag.</summary>
    private const ushort TileByteCounts = 325;

    /// <summary>The YCbCrSubSampling tag.</summary>
    private const ushort LumaChromaSubsampling = 530;

    /// <summary>The Photometric value of luma-chroma samples.</summary>
    private const ulong LumaChromaPhotometric = 6;

    /// <summary>The number of samples in a colour pixel.</summary>
    private const ulong ColorSamples = 3;

    /// <summary>The horizontal chroma subsampling factor of 4:1 sampling.</summary>
    private const ulong FourToOne = 4;

    /// <summary>The JPEG sampling byte of 4:1 horizontal luma sampling.</summary>
    private const byte FourToOneSampling = 0x41;

    /// <summary>The Compression value of JPEG.</summary>
    private const ushort JpegCompression = 7;

    /// <summary>A dimension that is not a multiple of the eight-pixel coding unit.</summary>
    private const int Unaligned = 12;

    /// <summary>A dimension that is a multiple of the eight-pixel coding unit.</summary>
    private const int Aligned = 16;

    /// <summary>The JPEG quality of the test tiles.</summary>
    private const int Quality = 90;

    /// <summary>The height of an image with two strips.</summary>
    private const int TwoStripRows = 24;

    /// <summary>The number of strips in the strip test image.</summary>
    private const int StripCount = 2;

    /// <summary>The first gray sample of the test image.</summary>
    private const int FirstSample = 40;

    /// <summary>Rejects a tile whose width or height is not a whole number of coding units.</summary>
    /// <param name="width">The tile width.</param>
    /// <param name="height">The tile height.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is rejected.</returns>
    [Test]
    [Arguments(Unaligned, Aligned)]
    [Arguments(Aligned, Unaligned)]
    public async Task Decode_UnalignedTile_ThrowsInvalidData(int width, int height, CancellationToken cancellationToken)
    {
        var jpeg = EncodeGray(width, height, cancellationToken);
        var file = TiffTestPage.Make(
            true,
            entries =>
            {
                _ = entries.Remove(TiffTestPage.StripOffsets);
                _ = entries.Remove(TiffTestPage.RowsPerStrip);
                _ = entries.Remove(TiffTestPage.StripByteCounts);
                entries[TiffTestPage.ImageWidth] = TiffTestEntry.Long(TiffTestPage.ImageWidth, (ulong)width);
                entries[TiffTestPage.ImageLength] = TiffTestEntry.Long(TiffTestPage.ImageLength, (ulong)height);
                entries[TiffTestPage.CompressionTag] = TiffTestEntry.Short(TiffTestPage.CompressionTag, JpegCompression);
                entries[TileWidth] = TiffTestEntry.Long(TileWidth, (ulong)width);
                entries[TileLength] = TiffTestEntry.Long(TileLength, (ulong)height);
                entries[TileOffsets] = TiffTestEntry.Long(TileOffsets, TiffTestFile.DataOffset);
                entries[TileByteCounts] = TiffTestEntry.Long(TileByteCounts, (ulong)jpeg.Length);
            },
            jpeg);
        var destination = new byte[width * height * ImageSize.PixelBytes];
        await Assert.That(() => TiffImages.Decode(file, 0, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a 16-pixel tile that holds half a macroblock of 4:1 horizontally subsampled colour.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is rejected.</returns>
    [Test]
    public async Task Decode_TileNarrowerThanFourToOneMacroblock_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var jpeg = JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.Frame(
                JpegMarker.StartOfFrame0,
                JpegTestStream.BytePrecision,
                Aligned,
                Aligned,
                JpegTestStream.Component(JpegTestStream.FirstComponent, FourToOneSampling, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.SecondComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable),
                JpegTestStream.Component(JpegTestStream.ThirdComponent, JpegTestStream.NoSampling, JpegTestStream.FirstTable)),
            JpegTestStream.Huffman(JpegTestStream.FirstTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.Huffman(JpegTestStream.DetailTable, JpegTestStream.ShortestCode, 0),
            JpegTestStream.SequentialScan(
                JpegTestStream.Selector(JpegTestStream.FirstComponent, JpegTestStream.FirstTable),
                JpegTestStream.Selector(JpegTestStream.SecondComponent, JpegTestStream.FirstTable),
                JpegTestStream.Selector(JpegTestStream.ThirdComponent, JpegTestStream.FirstTable)),
            JpegTestStream.End());
        var file = TiffTestPage.Make(
            true,
            entries =>
            {
                _ = entries.Remove(TiffTestPage.StripOffsets);
                _ = entries.Remove(TiffTestPage.RowsPerStrip);
                _ = entries.Remove(TiffTestPage.StripByteCounts);
                entries[TiffTestPage.ImageWidth] = TiffTestEntry.Long(TiffTestPage.ImageWidth, Aligned);
                entries[TiffTestPage.ImageLength] = TiffTestEntry.Long(TiffTestPage.ImageLength, Aligned);
                entries[TiffTestPage.CompressionTag] = TiffTestEntry.Short(TiffTestPage.CompressionTag, JpegCompression);
                entries[TiffTestPage.Photometric] = TiffTestEntry.Short(TiffTestPage.Photometric, LumaChromaPhotometric);
                entries[TiffTestPage.SamplesPerPixel] = TiffTestEntry.Short(TiffTestPage.SamplesPerPixel, ColorSamples);
                entries[TiffTestPage.BitsPerSample] = TiffTestEntry.Short(TiffTestPage.BitsPerSample, TiffTestPage.EightBits, TiffTestPage.EightBits, TiffTestPage.EightBits);
                entries[LumaChromaSubsampling] = TiffTestEntry.Short(LumaChromaSubsampling, FourToOne, 1);
                entries[TileWidth] = TiffTestEntry.Long(TileWidth, Aligned);
                entries[TileLength] = TiffTestEntry.Long(TileLength, Aligned);
                entries[TileOffsets] = TiffTestEntry.Long(TileOffsets, TiffTestFile.DataOffset);
                entries[TileByteCounts] = TiffTestEntry.Long(TileByteCounts, (ulong)jpeg.Length);
            },
            jpeg);
        var destination = new byte[Aligned * Aligned * ImageSize.PixelBytes];
        await Assert.That(() => TiffImages.Decode(file, 0, destination, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining("MCU-aligned");
    }

    /// <summary>Rejects a nonfinal strip whose height is not a whole number of coding units.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the page is rejected.</returns>
    [Test]
    public async Task Decode_UnalignedStrip_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var jpeg = EncodeGray(Aligned, Unaligned, cancellationToken);
        var strips = new byte[jpeg.Length * StripCount];
        jpeg.CopyTo(strips, 0);
        jpeg.CopyTo(strips, jpeg.Length);
        var file = TiffTestPage.Make(
            true,
            entries =>
            {
                entries[TiffTestPage.ImageWidth] = TiffTestEntry.Long(TiffTestPage.ImageWidth, Aligned);
                entries[TiffTestPage.ImageLength] = TiffTestEntry.Long(TiffTestPage.ImageLength, TwoStripRows);
                entries[TiffTestPage.CompressionTag] = TiffTestEntry.Short(TiffTestPage.CompressionTag, JpegCompression);
                entries[TiffTestPage.RowsPerStrip] = TiffTestEntry.Long(TiffTestPage.RowsPerStrip, Unaligned);
                entries[TiffTestPage.StripOffsets] = TiffTestEntry.Long(TiffTestPage.StripOffsets, TiffTestFile.DataOffset, TiffTestFile.DataOffset + (ulong)jpeg.Length);
                entries[TiffTestPage.StripByteCounts] = TiffTestEntry.Long(TiffTestPage.StripByteCounts, (ulong)jpeg.Length, (ulong)jpeg.Length);
            },
            strips);
        var destination = new byte[Aligned * TwoStripRows * ImageSize.PixelBytes];
        await Assert.That(() => TiffImages.Decode(file, 0, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Encodes a gray gradient as JPEG.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] EncodeGray(int width, int height, CancellationToken cancellationToken)
    {
        var pixels = new byte[width * height];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(FirstSample + (index % width));
        }

        var writer = new ArrayBufferWriter<byte>();
        HyperCodecs.Images.Jpeg.JpegEncoder.EncodeGray(pixels, new(width, height), Quality, writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }
}
