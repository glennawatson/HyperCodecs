// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks Windows BMP encoding modes against their stored headers and pixels.</summary>
public sealed class BmpOutputModesTests
{
    /// <summary>The offset of the bit depth in a Windows BMP file.</summary>
    private const int DepthOffset = 28;

    /// <summary>The offset of the pixel array position field.</summary>
    private const int PixelOffsetField = 10;

    /// <summary>The depth of a monochrome palette index.</summary>
    private const int Monochrome = 1;

    /// <summary>The depth of a four-bit palette index.</summary>
    private const int Nibble = 4;

    /// <summary>The depth of an eight-bit palette index.</summary>
    private const int IndexedByte = 8;

    /// <summary>The depth of a BGRA pixel.</summary>
    private const int Quad = 32;

    /// <summary>The number of pixels on one side of the small direct-colour image.</summary>
    private const int Side = 2;

    /// <summary>The largest fuzzed row width, including multi-packet rows.</summary>
    private const int Wide = 600;

    /// <summary>The largest fuzzed row count.</summary>
    private const int Tall = 6;

    /// <summary>The largest permitted RLE4 index.</summary>
    private const byte MaxNibble = 15;

    /// <summary>The number of RGB bytes in the full sixteen-entry palette.</summary>
    private const int PaletteBytes = 48;

    /// <summary>The number of generated RLE4 rasters.</summary>
    private const int FuzzCases = 200;

    /// <summary>The expected 24-bit Windows bitmap file, including BGR order and padding.</summary>
    private const string Bmp24 =
        "424D460000000000000036000000"
        + "28000000020000000200000001001800000000001000000000000000000000000000000000000000"
        + "0908070C0B0A00000302010605040000";

    /// <summary>Checks the exact headers and pixels for both 24-bit entry points.</summary>
    /// <param name="generic">Whether to use automatic depth selection.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_OpaquePixels_WritesWindowsRgb24(bool generic, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        var rgba = Convert.FromHexString("010203FF040506FF070809FF0A0B0CFF");
        var output = new ArrayBufferWriter<byte>();
        if (generic)
        {
            ImageEncoders.Encode(ImageFileFormat.Bmp, rgba, size, output, cancellationToken);
        }
        else
        {
            BmpImages.EncodeRedGreenBlue24(Convert.FromHexString("0102030405060708090A0B0C"), size, output, cancellationToken);
        }

        var decoded = new byte[rgba.Length];
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo(Bmp24);
        await Assert.That(BmpImages.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(decoded.AsSpan().SequenceEqual(rgba)).IsTrue();
    }

    /// <summary>Checks the generic writer detects alpha after a complete SIMD block.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Encode_LastPixelHasAlpha_PreservesAllChannels(CancellationToken cancellationToken)
    {
        const int Width = 5;
        var rgba = Convert.FromHexString("010203FF040506FF070809FF0A0B0CFF0D0E0FFE");
        var output = new ArrayBufferWriter<byte>();
        var decoded = new byte[rgba.Length];
        ImageEncoders.Encode(ImageFileFormat.Bmp, rgba, new(Width, 1), output, cancellationToken);

        await Assert.That((int)BinaryPrimitives.ReadUInt16LittleEndian(output.WrittenSpan[DepthOffset..])).IsEqualTo(Quad);
        _ = BmpImages.Decode(output.WrittenMemory, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(rgba)).IsTrue();
    }

    /// <summary>Checks the exact bit order and alignment of uncompressed indexed rows.</summary>
    /// <param name="depth">The requested index depth.</param>
    /// <param name="expectedPixels">The stored bytes for the three source indices.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(Monochrome, "A0000000")]
    [Arguments(Nibble, "10100000")]
    [Arguments(IndexedByte, "01000100")]
    public async Task EncodeIndexed_OddWidth_WritesPackedIndices(int depth, string expectedPixels, CancellationToken cancellationToken)
    {
        const int Width = 3;
        var output = new ArrayBufferWriter<byte>();
        BmpImages.EncodeIndexed([1, 0, 1], new(Width, 1), Convert.FromHexString("112233AABBCC"), depth, output, cancellationToken);

        await Assert.That((int)BinaryPrimitives.ReadUInt16LittleEndian(output.WrittenSpan[DepthOffset..])).IsEqualTo(depth);
        await Assert.That(Convert.ToHexString(PixelData(output))).IsEqualTo(expectedPixels);
    }

    /// <summary>Checks 5:5:5, 5:6:5 and BGRX against their exact pixel words.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task Encode_OpaquePackedLayouts_WriteSpecifiedWords(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var rgb = Convert.FromHexString("FF000000FF00");
        var size = new ImageSize(Side, 1);

        BmpImages.EncodeRedGreenBlue555(rgb, size, output, cancellationToken);
        await Assert.That(Convert.ToHexString(PixelData(output))).IsEqualTo("007CE003");
        output.Clear();

        BmpImages.EncodeRedGreenBlue565(rgb, size, output, cancellationToken);
        await Assert.That(Convert.ToHexString(PixelData(output))).IsEqualTo("00F8E007");
        output.Clear();

        BmpImages.EncodeRedGreenBlue32(rgb, size, output, cancellationToken);
        await Assert.That(Convert.ToHexString(PixelData(output))).IsEqualTo("0000FF0000FF0000");
    }

    /// <summary>Checks exact bitfields and decoder output for a 16-bit pixel with alpha.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeBitFields_Argb4444_RetainsPackedPixel(CancellationToken cancellationToken)
    {
        const int WordDepth = 16;
        var output = new ArrayBufferWriter<byte>();
        var size = new ImageSize(1, 1);
        var masks = new BmpChannelMasks(0x0F00, 0x00F0, 0x000F, 0xF000);
        BmpImages.EncodeBitFields(Convert.FromHexString("42A1"), size, WordDepth, masks, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(Convert.ToHexString(PixelData(output))).IsEqualTo("42A10000");
        await Assert.That(BmpImages.Decode(output.WrittenMemory, decoded, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(decoded)).IsEqualTo("114422AA");
    }

    /// <summary>Checks embedded compressed images retain their exact payload and decoded pixels.</summary>
    /// <param name="png">Whether to wrap a PNG instead of a JPEG.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task EncodeEmbedded_Image_RetainsCompressedPayload(bool png, CancellationToken cancellationToken)
    {
        var size = new ImageSize(1, 1);
        var encoded = new ArrayBufferWriter<byte>();
        var output = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(png ? ImageFileFormat.Png : ImageFileFormat.Jpeg, Convert.FromHexString("518290FF"), size, encoded, cancellationToken);
        if (png)
        {
            BmpImages.EncodeEmbeddedPng(encoded.WrittenSpan, output, cancellationToken);
        }
        else
        {
            BmpImages.EncodeEmbeddedJpeg(encoded.WrittenSpan, output, cancellationToken);
        }

        await Assert.That(PixelData(output).SequenceEqual(encoded.WrittenSpan)).IsTrue();
        var expected = ImageDecoders.Load(encoded.WrittenMemory, cancellationToken);
        var result = ImageDecoders.Load(output.WrittenMemory, cancellationToken);
        await Assert.That(result.Size).IsEqualTo(expected.Size);
        await Assert.That(result.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Checks literal nibbles, zero padding and end markers against the RLE4 wire layout.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EncodeRunLength4_LiteralsAndAlternatingRuns_WriteExactCommands(CancellationToken cancellationToken)
    {
        const int Width = 5;
        var output = new ArrayBufferWriter<byte>();
        var indices = Convert.FromHexString("00010203040001000100");
        var palette = new byte[PaletteBytes];
        BmpImages.EncodeRunLength4(indices, new(Width, Side), palette, output, cancellationToken);

        await Assert.That(Convert.ToHexString(PixelData(output))).IsEqualTo("0501000000050123400000000001");
    }

    /// <summary>Checks generated RLE4 files through the ordinary image decoder.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    [Test]
    public void EncodeRunLength4_GeneratedRasters_RoundTrip(CancellationToken cancellationToken)
    {
        var shapes = Gen.Select(Gen.Int[1, Wide], Gen.Int[1, Tall], static (width, height) => new ImageSize(width, height));
        Gen.SelectMany(shapes, static size => Gen.Byte[0, MaxNibble].Array[size.Width * size.Height], static (size, indices) => new IndexRaster(size, indices))
            .Sample(raster => RoundTrips(raster, cancellationToken), iter: FuzzCases, threads: 1);
    }

    /// <summary>Extracts the stored pixel data using the BMP file header.</summary>
    /// <param name="output">The completed BMP.</param>
    /// <returns>The bytes after the header and any tables.</returns>
    private static ReadOnlySpan<byte> PixelData(ArrayBufferWriter<byte> output) =>
        output.WrittenSpan[BinaryPrimitives.ReadInt32LittleEndian(output.WrittenSpan[PixelOffsetField..])..];

    /// <summary>Verifies that every decoded red sample matches its original palette index.</summary>
    /// <param name="raster">The generated index raster.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>Whether the dimensions and every sample agree.</returns>
    private static bool RoundTrips(IndexRaster raster, CancellationToken cancellationToken)
    {
        const int RgbChannels = 3;
        const int RgbaChannels = 4;
        var palette = new byte[PaletteBytes];
        for (var index = 0; index <= MaxNibble; index++)
        {
            palette[index * RgbChannels] = (byte)index;
        }

        var output = new ArrayBufferWriter<byte>();
        BmpImages.EncodeRunLength4(raster.Indices, raster.Size, palette, output, cancellationToken);
        var rgba = new byte[raster.Size.RedGreenBlueAlphaByteCount];
        if (BmpImages.Decode(output.WrittenMemory, rgba, cancellationToken) != raster.Size)
        {
            return false;
        }

        for (var index = 0; index < raster.Indices.Length; index++)
        {
            if (rgba[index * RgbaChannels] != raster.Indices[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated raster of unpacked four-bit indices.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Indices">The palette indices.</param>
    private sealed record IndexRaster(ImageSize Size, byte[] Indices);
}
