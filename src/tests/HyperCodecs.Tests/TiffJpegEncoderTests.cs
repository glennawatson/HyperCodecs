// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks baseline compression-7 files against TIFF Technical Note 2.</summary>
public sealed class TiffJpegEncoderTests
{
    /// <summary>Checks single and multiple strips with odd visible dimensions.</summary>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <param name="quality">The quantisation profile.</param>
    /// <param name="sampling">The chroma spacing.</param>
    /// <param name="expectedStrips">The expected strip count.</param>
    /// <param name="cancellationToken">Cancels encoding and comparison.</param>
    /// <returns>The marker and pixel checks.</returns>
    [Test]
    [Arguments(17, 19, 100, JpegChromaSubsampling.Yuv444, 1)]
    [Arguments(515, 259, 90, JpegChromaSubsampling.Yuv422, 3)]
    [Arguments(257, 517, 75, JpegChromaSubsampling.Yuv420, 3)]
    public async Task EncodeJpeg_AbbreviatedStrips_ReuseTablesAndKeepDimensions(
        int width,
        int height,
        int quality,
        JpegChromaSubsampling sampling,
        int expectedStrips,
        CancellationToken cancellationToken)
    {
        const int Seed = 73;
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        var tiff = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpeg(pixels, size, tiff, quality, sampling, cancellationToken);
        var layout = ReadLayout(tiff.WrittenMemory, size, false, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(layout.Valid).IsTrue();
        await Assert.That(layout.Count).IsEqualTo(expectedStrips);
        await Assert.That(TiffImages.Decode(tiff.WrittenMemory, 0, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(MatchesStandalone(pixels, size, layout.RowsPerStrip, decoded, quality, sampling, cancellationToken)).IsTrue();
    }

    /// <summary>Checks a thin gray image whose total height exceeds a JPEG frame's 16-bit field.</summary>
    /// <param name="cancellationToken">Cancels the write or read.</param>
    /// <returns>The grayscale directory and end-of-page checks.</returns>
    [Test]
    public async Task EncodeJpegGray_TallPage_UsesShortIndependentFrames(CancellationToken cancellationToken)
    {
        const int Height = 65_539;
        const byte Gray = 67;
        const int Quality = 90;
        var size = new ImageSize(1, Height);
        var pixels = new byte[Height];
        pixels.AsSpan().Fill(Gray);
        var encoded = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpegGray(pixels, size, encoded, Quality, cancellationToken);
        var layout = ReadLayout(encoded.WrittenMemory, size, true, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(layout.Valid).IsTrue();
        await Assert.That(layout.Count).IsGreaterThan(1);
        await Assert.That(TiffImages.Decode(encoded.WrittenMemory, 0, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(decoded.AsSpan(0, ImageSize.PixelBytes))).IsEqualTo("434343FF");
        await Assert.That(Convert.ToHexString(decoded.AsSpan(decoded.Length - ImageSize.PixelBytes))).IsEqualTo("434343FF");
    }

    /// <summary>Rejects invalid frame dimensions or quality before appending any TIFF data.</summary>
    /// <param name="width">The page width.</param>
    /// <param name="height">The page height.</param>
    /// <param name="quality">The supplied JPEG quality.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The argument validation checks.</returns>
    [Test]
    [Arguments(0, 1, 90)]
    [Arguments(65_536, 1, 90)]
    [Arguments(1, 0, 90)]
    [Arguments(1, 1, 0)]
    [Arguments(1, 1, 101)]
    [Arguments(1, 1, 90)]
    public async Task EncodeJpegGray_InvalidInput_DoesNotWrite(int width, int height, int quality, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => TiffImages.EncodeJpegGray([], new(width, height), output, quality, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks varying quality levels and odd dimensions against the same image encoded as standalone JPEG.</summary>
    /// <param name="sampling">The JPEG chroma spacing.</param>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <returns>The sampling property check.</returns>
    [Test]
    [Arguments(JpegChromaSubsampling.Yuv444)]
    [Arguments(JpegChromaSubsampling.Yuv422)]
    [Arguments(JpegChromaSubsampling.Yuv420)]
    public async Task EncodeJpeg_GeneratedPictures_MatchStandaloneJpeg(JpegChromaSubsampling sampling, CancellationToken cancellationToken)
    {
        const int Limit = 35;
        const int Cases = 80;
        const int MaximumQuality = 100;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, Limit], Gen.Int[1, Limit], static (width, height) => new ImageSize(width, height));
        var pictures = Gen.Select(sizes, Gen.Int[1, MaximumQuality], Gen.Int, static (size, quality, seed) => new Picture(size, quality, seed));
        await Assert.That(() => pictures.Sample(
            picture => VerifyGenerated(picture, sampling, cancellationToken),
            seed: Seed,
            iter: Cases,
            threads: 1)).ThrowsNothing();
    }

    /// <summary>Checks that the table stream contains only DQT and DHT between SOI and EOI.</summary>
    /// <param name="tables">The raw JPEGTables tag.</param>
    /// <returns>Whether it has the required marker sequence.</returns>
    internal static bool HasSharedTables(ReadOnlySpan<byte> tables)
    {
        const ushort StartOfImage = 0xFFD8;
        const ushort DefineDefineQuantizationTable = 0xFFDB;
        const ushort DefineDefineHuffmanTable = 0xFFC4;
        const ushort EndOfImage = 0xFFD9;
        const int MarkerBytes = sizeof(ushort);
        if (tables.Length < sizeof(ulong) || BinaryPrimitives.ReadUInt16BigEndian(tables) != StartOfImage
            || BinaryPrimitives.ReadUInt16BigEndian(tables[MarkerBytes..]) != DefineDefineQuantizationTable)
        {
            return false;
        }

        var huffman = (MarkerBytes + MarkerBytes) + BinaryPrimitives.ReadUInt16BigEndian(tables[(MarkerBytes + MarkerBytes)..]);
        var end = huffman + MarkerBytes + BinaryPrimitives.ReadUInt16BigEndian(tables[(huffman + MarkerBytes)..]);
        return BinaryPrimitives.ReadUInt16BigEndian(tables[huffman..]) == DefineDefineHuffmanTable
            && end + MarkerBytes == tables.Length && BinaryPrimitives.ReadUInt16BigEndian(tables[end..]) == EndOfImage;
    }

    /// <summary>Checks an image strip has no tables and reports its exact stored dimensions.</summary>
    /// <param name="strip">The strip's JPEG datastream.</param>
    /// <param name="size">The visible strip dimensions.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the strip is abbreviated baseline JPEG.</returns>
    internal static bool IsAbbreviated(ReadOnlySpan<byte> strip, ImageSize size, CancellationToken cancellationToken)
    {
        const int StartOfFrameLengthOffset = sizeof(uint);
        const ushort Scan = 0xFFDA;
        var header = JpegHeader.Read(strip, sizeOnly: false, cancellationToken);
        var startOfFrameBytes = BinaryPrimitives.ReadUInt16BigEndian(strip[StartOfFrameLengthOffset..]);
        return strip.StartsWith<byte>([0xFF, 0xD8, 0xFF, 0xC0])
            && BinaryPrimitives.ReadUInt16BigEndian(strip[(StartOfFrameLengthOffset + startOfFrameBytes)..]) == Scan
            && header.Size == size && strip.EndsWith<byte>([0xFF, 0xD9]);
    }

    /// <summary>Checks the directory, shared tables and every strip header without decoding pixels.</summary>
    /// <param name="file">The TIFF bytes.</param>
    /// <param name="size">The source dimensions.</param>
    /// <param name="gray">Whether the file is grayscale.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The validated strip count and height.</returns>
    private static StripCheck ReadLayout(ReadOnlyMemory<byte> file, ImageSize size, bool gray, CancellationToken cancellationToken)
    {
        var directory = TiffDirectoryReader.ReadPage(file.Span, 0, cancellationToken);
        var fields = new TiffPageFields(file.Span, directory, cancellationToken);
        var rows = (int)fields.Scalar(TiffTag.RowsPerStrip, 0);
        var offsets = fields.Integers(TiffTag.StripOffsets);
        var lengths = fields.Integers(TiffTag.StripByteCounts);
        var photo = gray ? TiffPhotometric.BlackIsZero : TiffPhotometric.LumaChroma;
        if (fields.Scalar(TiffTag.Photometric, 0) != (uint)photo || fields.Scalar(TiffTag.Compression, 0) != TiffCompression.Jpeg
            || !HasSharedTables(fields.RawValues(TiffTag.JpegTables, TiffFieldType.Undefined)))
        {
            return default;
        }

        for (var index = 0; index < offsets.Count; index++)
        {
            var offset = (int)offsets.Get(index);
            var strip = file.Span.Slice(offset, (int)lengths.Get(index));
            var frameSize = new ImageSize(size.Width, Math.Min(rows, size.Height - (index * rows)));
            if ((offset & 1) != 0 || !IsAbbreviated(strip, frameSize, cancellationToken))
            {
                return default;
            }
        }

        return new(true, offsets.Count, rows);
    }

    /// <summary>Compares each TIFF strip to independent standalone framing of the same pixels.</summary>
    /// <param name="pixels">The source red-green-blue-alpha raster.</param>
    /// <param name="size">The complete page dimensions.</param>
    /// <param name="rowsPerStrip">The nominal stored row count.</param>
    /// <param name="decoded">The pixels decoded through the TIFF reader.</param>
    /// <param name="quality">The shared JPEG quality.</param>
    /// <param name="sampling">The JPEG chroma spacing.</param>
    /// <param name="cancellationToken">Cancels reference encoding and decoding.</param>
    /// <returns>Whether all the pixels match.</returns>
    private static bool MatchesStandalone(
        ReadOnlySpan<byte> pixels,
        ImageSize size,
        int rowsPerStrip,
        ReadOnlySpan<byte> decoded,
        int quality,
        JpegChromaSubsampling sampling,
        CancellationToken cancellationToken)
    {
        var jpeg = new ArrayBufferWriter<byte>();
        var output = new byte[new ImageSize(size.Width, rowsPerStrip).RedGreenBlueAlphaByteCount];
        var rowBytes = size.Width * ImageSize.PixelBytes;
        while (!pixels.IsEmpty)
        {
            var bytes = Math.Min(output.Length, pixels.Length);
            var strip = new ImageSize(size.Width, bytes / rowBytes);
            jpeg.ResetWrittenCount();
            JpegEncoder.Encode(pixels[..bytes], strip, quality, sampling, jpeg, cancellationToken);
            _ = ImageDecoders.Decode(jpeg.WrittenMemory, output.AsSpan(0, bytes), cancellationToken);
            if (!decoded[..bytes].SequenceEqual(output.AsSpan(0, bytes)))
            {
                return false;
            }

            pixels = pixels[bytes..];
            decoded = decoded[bytes..];
        }

        return true;
    }

    /// <summary>Checks one generated JPEG-compressed page.</summary>
    /// <param name="picture">The generated dimensions, quality and color seed.</param>
    /// <param name="sampling">The JPEG sampling profile.</param>
    /// <param name="cancellationToken">Cancels writing and reading.</param>
    /// <returns>Whether the TIFF preserves the standalone JPEG output.</returns>
    private static bool VerifyGenerated(Picture picture, JpegChromaSubsampling sampling, CancellationToken cancellationToken)
    {
        var (size, quality, seed) = picture;
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(seed).NextBytes(pixels);
        var tiff = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpeg(pixels, size, tiff, quality, sampling, cancellationToken);
        var output = new byte[pixels.Length];
        var actual = TiffImages.Decode(tiff.WrittenMemory, 0, output, cancellationToken);
        return actual == size && MatchesStandalone(pixels, size, size.Height, output, quality, sampling, cancellationToken);
    }

    /// <summary>The observed TIFF JPEG strip structure.</summary>
    /// <param name="Valid">Whether all of the marker and directory checks succeeded.</param>
    /// <param name="Count">The number of abbreviated strips.</param>
    /// <param name="RowsPerStrip">The nominal strip height.</param>
    private readonly record struct StripCheck(bool Valid, int Count, int RowsPerStrip);

    /// <summary>The generated JPEG input parameters.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Quality">The lossy quantisation profile.</param>
    /// <param name="Seed">The color generator state.</param>
    private readonly record struct Picture(ImageSize Size, int Quality, int Seed);
}
