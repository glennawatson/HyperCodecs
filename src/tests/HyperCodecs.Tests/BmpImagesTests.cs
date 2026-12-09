// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks Windows BMP and packed DIB pixel layouts against explicit reference pixels.</summary>
public sealed class BmpImagesTests
{
    /// <summary>The two 24-bit BGR rows have two bytes of padding each.</summary>
    private const string BottomUp =
        "28000000020000000200000001001800000000000000000000000000000000000000000000000000"
        + "FF0000FFFFFFAABB0000FF00FF00CCDD";

    /// <summary>A 24-bit row with a full shuffle block, a scalar tail, and nonzero alignment bytes.</summary>
    private const string WideRedGreenBlue24 =
        "28000000070000000100000001001800000000001800000000000000000000000000000000000000"
        + "0302010605040908070C0B0A0F0E0D121110151413AABBCC";

    /// <summary>The V3 header has explicit shared-layout masks for red, green, blue and alpha.</summary>
    private const string Alpha =
        "3800000001000000FFFFFFFF01002000030000000400000000000000000000000000000000000000"
        + "0000FF0000FF0000FF000000000000FF"
        + "11223344";

    /// <summary>The info header is followed by the external 16-bit 5-6-5 channel masks.</summary>
    private const string Masks565 =
        "28000000010000000100000001001000030000000400000000000000000000000000000000000000"
        + "00F80000E00700001F000000"
        + "10FC0000";

    /// <summary>A bitmap with a reserved byte in every BGRX pixel.</summary>
    private const string ReservedByte =
        "28000000020000000100000001002000000000000800000000000000000000000000000000000000"
        + "11223300FF0080FA";

    /// <summary>A V3 bitmap with R10, G10, B10, and A2 masks.</summary>
    private const string Masks1010102 =
        "3800000001000000FFFFFFFF01002000030000000400000000000000000000000000000000000000"
        + "0000F03F00FC0F00FF030000000000C0FF031880";

    /// <summary>A one-bit palette with green and red rather than black and white.</summary>
    private const string ColourMonochrome = "0C000000030001000100010000FF000000FFA0000000";

    /// <summary>The core header stores monochrome pixels and RGBTRIPLE palette entries.</summary>
    private const string CoreMonochrome = "0C0000000300010001000100000000FFFFFFA0000000";

    /// <summary>The RLE4 bitmap has one alternating encoded run and an odd absolute run.</summary>
    private const string RunLength4 =
        "28000000050000000200000001000400020000000C00000000000000000000000300000000000000"
        + "000000000000FF0000FF0000"
        + "051200000005121210000001";

    /// <summary>The RLE8 bitmap combines a delta, an absolute run with word padding, EOL and EOB.</summary>
    private const string RunLength8 =
        "28000000050000000200000001000800010000001000000000000000000000000300000000000000"
        + "000000000000FF0000FF0000"
        + "000201000003010201AA000002020001";

    /// <summary>An RLE8 bitmap with a blue background, vertical deltas, and an early end marker.</summary>
    private const string SparseRunLength8 =
        "28000000040000000500000001000800010000000E00000000000000000000000200000000000000"
        + "FF0000000000FF00"
        + "0002010202010002000101010001";

    /// <summary>The RLE4 bitmap includes absolute and alternating runs starting at odd columns.</summary>
    private const string RunLength4OddColumns =
        "28000000080000000100000001000400020000000A00000000000000000000000400000000000000"
        + "000000000000FF0000FF0000FF000000"
        + "01100004231203310001";

    /// <summary>The final low nibble and the row alignment bytes of this top-down bitmap are not pixels.</summary>
    private const string TopDownIndexed =
        "2800000003000000FEFFFFFF01000400000000000800000000000000000000000300000000000000"
        + "000000000000FF0000FF0000"
        + "120FFEDC201FFEDC";

    /// <summary>The offset of bfOffBits in a BMP file.</summary>
    private const int FilePixelOffsetField = 10;

    /// <summary>The number of image rows in the independent PNG fixture.</summary>
    private const int PngHeight = 193;

    /// <summary>The number of image columns in the independent PNG fixture.</summary>
    private const int PngWidth = 257;

    /// <summary>The largest width or height passed through the decoder by the mutation harness.</summary>
    private const int FuzzDimension = 32;

    /// <summary>The byte used to detect writes outside the active destination.</summary>
    private const byte FuzzCanary = 0xA5;

    /// <summary>Verifies unpacking, row orientation, alpha masks and both kinds of RLE runs.</summary>
    /// <param name="dib">A complete packed DIB, as hexadecimal bytes.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <param name="redGreenBlueAlpha">The expected top-down, packed RGBA bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BottomUp, 2, 2, "FF0000FF00FF00FF0000FFFFFFFFFFFF")]
    [Arguments(Alpha, 1, 1, "33221144")]
    [Arguments(Masks565, 1, 1, "FF8284FF")]
    [Arguments(CoreMonochrome, 3, 1, "FFFFFFFF000000FFFFFFFFFF")]
    [Arguments(RunLength4, 5, 2, "FF0000FF00FF00FFFF0000FF00FF00FFFF0000FFFF0000FF00FF00FFFF0000FF00FF00FFFF0000FF")]
    [Arguments(RunLength8, 5, 2, "00FF00FF00FF00FF000000FF000000FF000000FF000000FFFF0000FF00FF00FFFF0000FF000000FF")]
    public async Task DecodeDib_ValidStorageLayout_MatchesReference(string dib, int width, int height, string redGreenBlueAlpha)
    {
        var source = Convert.FromHexString(dib);
        var size = new ImageSize(width, height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(BmpImages.GetDibSize(source, CancellationToken.None)).IsEqualTo(size);
        await Assert.That(BmpImages.DecodeDib(source, output, CancellationToken.None)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(redGreenBlueAlpha);
    }

    /// <summary>Checks compact output from independent DIB rows and run-length commands.</summary>
    /// <param name="dib">The source DIB in hexadecimal.</param>
    /// <param name="format">The expected raster layout.</param>
    /// <param name="expected">The complete packed output, top row first.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The output layout, bytes, and canary assertions.</returns>
    [Test]
    [Arguments(BottomUp, BmpRasterFormat.RedGreenBlue24, "FF000000FF000000FFFFFFFF")]
    [Arguments(WideRedGreenBlue24, BmpRasterFormat.RedGreenBlue24, "0102030405060708090A0B0C0D0E0F101112131415")]
    [Arguments(ReservedByte, BmpRasterFormat.RedGreenBlue24, "3322118000FF")]
    [Arguments(Masks565, BmpRasterFormat.RedGreenBlue24, "FF8183")]
    [Arguments(Alpha, BmpRasterFormat.BlueGreenRedAlpha32, "11223344")]
    [Arguments(Masks1010102, BmpRasterFormat.BlueGreenRedAlpha32, "FF7F00AA")]
    [Arguments(CoreMonochrome, BmpRasterFormat.Bilevel1, "A0")]
    [Arguments(ColourMonochrome, BmpRasterFormat.RedGreenBlue24, "FF000000FF00FF0000")]
    [Arguments(TopDownIndexed, BmpRasterFormat.RedGreenBlue24, "FF000000FF0000000000FF00000000FF0000")]
    [Arguments(RunLength4, BmpRasterFormat.RedGreenBlue24, "FF000000FF00FF000000FF00FF0000" + "FF000000FF00FF000000FF00FF0000")]
    [Arguments(RunLength8, BmpRasterFormat.RedGreenBlue24, "00FF0000FF00000000000000000000" + "000000FF000000FF00FF0000000000")]
    [Arguments(SparseRunLength8, BmpRasterFormat.RedGreenBlue24, "0000FF0000FF0000FF0000FF" + "0000FF0000FF0000FFFF0000" + "0000FFFF0000FF00000000FF"
        + "0000FF0000FF0000FF0000FF" + "0000FF0000FF0000FF0000FF")]
    public async Task DecodeRaster_ValidStorageLayout_MatchesReference(string dib, BmpRasterFormat format, string expected, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenRasterDib(Convert.FromHexString(dib), cancellationToken);
        var byteCount = image.ByteCount;
        var expectedByteCount = image.RowBytes * image.Size.Height;
        var actualFormat = image.Format;
        var output = new byte[byteCount + 1];
        output.AsSpan().Fill(FuzzCanary);
        image.Decode(output, cancellationToken);
        await Assert.That(actualFormat).IsEqualTo(format);
        await Assert.That(byteCount).IsEqualTo(expectedByteCount);
        await Assert.That(Convert.ToHexString(output.AsSpan(0, byteCount))).IsEqualTo(expected);
        await Assert.That(output[^1]).IsEqualTo(FuzzCanary);
    }

    /// <summary>Checks that explicit file offsets and checked output bounds apply to the compact bitmap view.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded bytes and destination validation assertions.</returns>
    [Test]
    public async Task OpenRaster_ExplicitFileOffset_UsesOnlyTheDeclaredPixels(CancellationToken cancellationToken)
    {
        var file = WrapRedGreenBlue24(Convert.FromHexString(BottomUp), sizeof(uint));
        var raster = BmpImages.OpenRaster(file, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FF000000FF000000FFFFFFFF");
        await Assert.That(() => BmpImages.OpenRaster(file, cancellationToken).Decode([], cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => BmpImages.OpenRaster(file, cancellationToken).Decode(file, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => default(BmpRaster).Decode([], cancellationToken)).Throws<InvalidOperationException>();
    }

    /// <summary>Rejects indices missing from a short palette, including in a complete shuffle block.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The invalid data assertion.</returns>
    [Test]
    public async Task DecodeRaster_WideRowWithMissingPaletteEntry_Throws(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(
            "28000000100000000100000001000800000000001000000000000000000000000100000000000000"
            + "10111200" + "00000000000000000000000000000001");
        const int Width = 16;
        var output = new byte[Width * PackedRedGreenBlueSamples.PixelBytes];
        await Assert.That(() => BmpImages.OpenRasterDib(source, cancellationToken).Decode(output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that compatibility uses physical bounds and extends a short palette without changing strict decoding.</summary>
    /// <param name="token">Cancels header parsing and decoding.</param>
    /// <returns>The strict errors and exact compatible output.</returns>
    [Test]
    public async Task OpenRaster_CompatibleMode_HandlesMissingSizeAndPaletteEntry(CancellationToken token)
    {
        var file = Convert.FromHexString(
            "424D00000000000000003A000000"
            + "28000000100000000100000001000800000000001000000000000000000000000100000000000000"
            + "10111200" + "000000000000000000000000000000FF");
        await Assert.That(() => BmpImages.OpenRaster(file, token).Decode([], token)).Throws<InvalidDataException>();
        var compatible = BmpImages.OpenRaster(file, BmpRasterReadMode.Compatible, token);
        var output = new byte[compatible.ByteCount];
        compatible.Decode(output, token);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(string.Concat(Enumerable.Repeat("121110", compatible.Size.Width)));

        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(sizeof(ushort)), file.Length);
        await Assert.That(() => BmpImages.OpenRaster(file, token).Decode(output, token)).Throws<InvalidDataException>();
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(FilePixelOffsetField), file.Length + 1);
        await Assert.That(() => BmpImages.OpenRaster(file, BmpRasterReadMode.Compatible, token).Decode(output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks arbitrary masked rows, including short rows and partial SIMD blocks.</summary>
    /// <param name="topDown">Whether the source stores the top row first.</param>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void DecodeRaster_GeneratedMaskedRows_PreserveStraightAlpha(bool topDown, CancellationToken cancellationToken)
    {
        const int MaximumWidth = 97;
        const int Height = 3;
        const int Iterations = 64;
        Gen.SelectMany(Gen.Int[1, MaximumWidth], static width => Gen.Byte.Array[width * Height * ImageSize.PixelBytes]).Sample(
            pixels => MatchesMaskedRaster(pixels, Height, topDown, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks the original index depth, top-down row order and RGB palette.</summary>
    /// <param name="dib">The packed DIB as hexadecimal bytes.</param>
    /// <param name="depth">The expected number of bits per index.</param>
    /// <param name="indices">The expected top-down packed indices.</param>
    /// <param name="palette">The expected RGB palette in index order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CoreMonochrome, 1, "A0", "000000FFFFFF")]
    [Arguments(RunLength4, 4, "121210121210", "000000FF000000FF00")]
    [Arguments(RunLength4OddColumns, 4, "12312313", "000000FF000000FF000000FF")]
    [Arguments(RunLength8, 8, "02020000000001020100", "000000FF000000FF00")]
    [Arguments(TopDownIndexed, 4, "12002010", "000000FF000000FF00")]
    public async Task OpenIndexedDib_DecodesPackedIndicesAndPalette(string dib, int depth, string indices, string palette, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenIndexedDib(Convert.FromHexString(dib), cancellationToken);
        var decoded = new byte[image.ByteCount + 1];
        decoded[^1] = FuzzCanary;
        var redGreenBlue = new byte[palette.Length / sizeof(ushort)];
        image.Decode(decoded, cancellationToken);
        image.CopyPaletteRedGreenBlue(redGreenBlue, cancellationToken);
        await Assert.That(image.BitDepth).IsEqualTo(depth);
        await Assert.That(Convert.ToHexString(decoded.AsSpan(0, decoded.Length - 1))).IsEqualTo(indices);
        await Assert.That(decoded[^1]).IsEqualTo(FuzzCanary);
        await Assert.That(Convert.ToHexString(redGreenBlue)).IsEqualTo(palette);
    }

    /// <summary>Checks black-and-white polarity without losing the original indices or including unused bits.</summary>
    /// <param name="dib">A DIB with either palette order and nonzero bits after the third pixel.</param>
    /// <param name="whiteIsOne">The normalized bilevel samples.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("0C0000000300010001000100000000FFFFFFBF000000", 0xA0)]
    [Arguments("0C0000000300010001000100FFFFFF000000BF000000", 0x40)]
    public async Task DecodeBilevel_NormalizesPalettePolarity(string dib, int whiteIsOne, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenIndexedDib(Convert.FromHexString(dib), cancellationToken);
        var indices = new byte[image.ByteCount];
        var bilevel = new byte[image.ByteCount];
        image.Decode(indices, cancellationToken);
        image.DecodeBilevel(bilevel, cancellationToken);
        await Assert.That(image.IsBlackAndWhite).IsTrue();
        await Assert.That(Convert.ToHexString(indices)).IsEqualTo("A0");
        await Assert.That((int)bilevel[0]).IsEqualTo(whiteIsOne);
    }

    /// <summary>Checks that a visible index outside the palette is rejected.</summary>
    /// <param name="dib">The packed DIB with a missing palette entry.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("280000000300000001000000010001000000000004000000000000000000000001000000000000000000000040000000")]
    [Arguments("280000000300000001000000010004000000000004000000000000000000000001000000000000000000000001000000")]
    [Arguments("280000000300000001000000010004000000000004000000000000000000000001000000000000000000000000100000")]
    [Arguments("280000000100000001000000010008000000000004000000000000000000000001000000000000000000000001000000")]
    [Arguments("280000000100000001000000010008000100000004000000000000000000000001000000000000000000000001010001")]
    public async Task DecodeIndexed_MissingPaletteEntry_ThrowsInvalidDataException(string dib, CancellationToken cancellationToken) =>
        await Assert.That(() => DecodeIndexedDib(Convert.FromHexString(dib), cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Rejects a truecolor DIB rather than reinterpreting samples as indices.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OpenIndexedDib_Truecolor_ThrowsNotSupportedException(CancellationToken cancellationToken) =>
        await Assert.That(() => DecodeIndexedDib(Convert.FromHexString(BottomUp), cancellationToken)).Throws<NotSupportedException>();

    /// <summary>Rejects bilevel output for an indexed image with more than two colours.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBilevel_NonBilevelPalette_ThrowsNotSupportedException(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(RunLength4);
        await Assert.That(() => BmpImages.OpenIndexedDib(source, cancellationToken).DecodeBilevel([], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects caller storage that would overwrite the source or cannot hold the output.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeIndexed_InvalidDestination_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(CoreMonochrome);
        await Assert.That(() => BmpImages.OpenIndexedDib(source, cancellationToken).Decode([], cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => BmpImages.OpenIndexedDib(source, cancellationToken).Decode(source, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(Convert.ToHexString(source)).IsEqualTo(CoreMonochrome);
    }

    /// <summary>Rejects reading palette data from a view that did not open a bitmap.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyPaletteRedGreenBlue_DefaultView_ThrowsInvalidOperationException(CancellationToken cancellationToken) =>
        await Assert.That(() => default(BmpIndexedImage).CopyPaletteRedGreenBlue([], cancellationToken)).Throws<InvalidOperationException>();

    /// <summary>Verifies that BMP file offsets can skip a gap before the pixel array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PixelOffsetIncludesGap_MatchesReference()
    {
        const int Width = 2;
        const int Height = 2;
        var dib = Convert.FromHexString(BottomUp);
        var source = WrapRedGreenBlue24(dib, sizeof(uint));
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(BmpImages.GetSize(source, CancellationToken.None)).IsEqualTo(size);
        await Assert.That(BmpImages.Decode(source, output, CancellationToken.None)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FF0000FF00FF00FF0000FFFFFFFFFFFF");
    }

    /// <summary>Verifies that a BI_PNG payload retains the independent fixture's row order and pixel values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeDib_EmbeddedPng_MatchesReference()
    {
        const int HeightField = 8;
        const int PlanesField = 12;
        const int CompressionField = 16;
        const int ImageLengthField = 20;
        var token = CancellationToken.None;
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-gradient-rgb.png");
        var png = await File.ReadAllBytesAsync(path, token);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", token);
        var dib = new byte[BmpHeader.InformationLength + png.Length];
        BinaryPrimitives.WriteInt32LittleEndian(dib, BmpHeader.InformationLength);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(sizeof(uint)), PngWidth);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(HeightField), PngHeight);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(PlanesField), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(CompressionField), (uint)BmpCompression.Png);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(ImageLengthField), png.Length);
        png.CopyTo(dib.AsSpan(BmpHeader.InformationLength));

        var size = new ImageSize(PngWidth, PngHeight);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(BmpImages.DecodeDib(dib, output, token)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
        await Assert.That(() => BmpImages.OpenRasterDib(dib, token).RowBytes).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a short pixel payload instead of treating implicit bytes as pixels.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeDib_TruncatedRow_ThrowsInvalidDataException()
    {
        var source = Convert.FromHexString(BottomUp);
        var size = BmpImages.GetDibSize(source, CancellationToken.None);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => BmpImages.DecodeDib(source.AsMemory(0, source.Length - 1), output, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a run that would cross the end of its scanline.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeDib_EncodedRunCrossesBoundary_ThrowsInvalidDataException()
    {
        const int FirstRun = BmpHeader.InformationLength + (3 * sizeof(uint));
        const byte RunLength = 6;
        var source = Convert.FromHexString(RunLength4);
        var size = BmpImages.GetDibSize(source, CancellationToken.None);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        source[FirstRun] = RunLength;
        await Assert.That(() => BmpImages.DecodeDib(source, output, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Honours cancellation before reading the bitmap header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetDibSize_Cancelled_ThrowsOperationCanceledException()
    {
        var source = Convert.FromHexString(BottomUp);
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => BmpImages.GetDibSize(source, token)).Throws<OperationCanceledException>();
    }

    /// <summary>Verifies the vector body and the scalar tail against byte-wise colour conversion.</summary>
    /// <param name="stride">The bytes per stored pixel, with or without a reserved byte.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BmpBlueGreenRedRows.BlueGreenRedBytes)]
    [Arguments(sizeof(uint))]
    public async Task DecodeBlueGreenRed_VectorBlocksAndTail_MatchReference(int stride)
    {
        const int Width = 17;
        var source = new byte[(Width * stride) + 1];
        var expected = new byte[Width * ImageSize.PixelBytes];
        var scalar = new byte[expected.Length];
        var vector = new byte[expected.Length];
        new SeededRandom(0).NextBytes(source);
        GenerateBlueGreenRedReference(source, expected, stride);
        BmpBlueGreenRedRows.Decode(source, scalar, stride, vectorize: false);
        BmpBlueGreenRedRows.Decode(source, vector, stride, BmpBlueGreenRedRows.IsShuffleAccelerated);
        await Assert.That(scalar.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(vector.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Mutates every input bit and rejects unexpected errors or writes outside the output span.</summary>
    /// <param name="dib">The known-valid DIB used as a mutation seed.</param>
    /// <param name="asFile">Whether the seed should include the BMP file header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BottomUp, false)]
    [Arguments(BottomUp, true)]
    [Arguments(Alpha, false)]
    [Arguments(Masks565, false)]
    [Arguments(CoreMonochrome, false)]
    [Arguments(RunLength4, false)]
    [Arguments(RunLength8, false)]
    public async Task Decode_SingleBitMutations_StayWithinOutput(string dib, bool asFile)
    {
        var source = Convert.FromHexString(dib);
        if (asFile)
        {
            source = WrapRedGreenBlue24(source, sizeof(uint));
        }

        var buffer = new byte[(FuzzDimension * FuzzDimension * ImageSize.PixelBytes) + sizeof(ulong)];
        await Assert.That(FindMutationWithOutOfBoundsWrite(source, buffer, asFile, CancellationToken.None)).IsEqualTo(-1);
    }

    /// <summary>Checks that every incomplete prefix is reported as truncated input.</summary>
    /// <param name="dib">The complete DIB used as a truncation seed.</param>
    /// <param name="width">The intact image width.</param>
    /// <param name="height">The intact image height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(BottomUp, 2, 2)]
    [Arguments(Masks565, 1, 1)]
    [Arguments(CoreMonochrome, 3, 1)]
    [Arguments(RunLength4, 5, 2)]
    [Arguments(RunLength8, 5, 2)]
    public async Task DecodeDib_TruncatedPrefixes_ThrowInvalidDataException(string dib, int width, int height)
    {
        var source = Convert.FromHexString(dib);
        var size = new ImageSize(width, height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        for (var length = 0; length < source.Length; length++)
        {
            var prefix = source.AsMemory(0, length);
            await Assert.That(() => BmpImages.DecodeDib(prefix, output, CancellationToken.None)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Wraps an uncompressed BGR24 DIB in a file header with a gap before the pixels.</summary>
    /// <param name="dib">The DIB with no gap between its header and pixel array.</param>
    /// <param name="gap">The number of bytes before the pixel array.</param>
    /// <returns>The BMP file bytes.</returns>
    private static byte[] WrapRedGreenBlue24(ReadOnlySpan<byte> dib, int gap)
    {
        var offset = BmpFileHeader.Length + BmpHeader.InformationLength + gap;
        var source = new byte[BmpFileHeader.Length + dib.Length + gap];
        "BM"u8.CopyTo(source);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(sizeof(ushort)), source.Length);
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(FilePixelOffsetField), offset);
        dib[..BmpHeader.InformationLength].CopyTo(source.AsSpan(BmpFileHeader.Length));
        dib[BmpHeader.InformationLength..].CopyTo(source.AsSpan(offset));
        return source;
    }

    /// <summary>Compares compact output against the declared channel order of generated rows.</summary>
    /// <param name="pixels">RGBA bytes to store in the file's row order.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="topDown">Whether the first stored row is the top row.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether all channels and the output canary matched.</returns>
    private static bool MatchesMaskedRaster(ReadOnlySpan<byte> pixels, int height, bool topDown, CancellationToken cancellationToken)
    {
        const int HeightField = sizeof(ulong);
        const int ImageLengthField = 20;
        const uint RedMask = 0x000000FF;
        const uint BlueMask = 0x00FF0000;
        var rowBytes = pixels.Length / height;
        var width = rowBytes / ImageSize.PixelBytes;
        var dib = new byte[BmpHeader.V3Length + pixels.Length];
        Convert.FromHexString(Alpha).AsSpan(0, BmpHeader.V3Length).CopyTo(dib);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(sizeof(uint)), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(HeightField), topDown ? -height : height);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(ImageLengthField), pixels.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(BmpHeader.InformationLength), RedMask);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(BmpHeader.InformationLength + sizeof(ulong)), BlueMask);
        pixels.CopyTo(dib.AsSpan(BmpHeader.V3Length));

        var raster = BmpImages.OpenRasterDib(dib, cancellationToken);
        var output = new byte[pixels.Length + 1];
        output[^1] = FuzzCanary;
        raster.Decode(output, cancellationToken);
        return raster.Format == BmpRasterFormat.BlueGreenRedAlpha32 && output[^1] == FuzzCanary && MatchesBlueGreenRedAlphaRows(pixels, output, rowBytes, height, topDown);
    }

    /// <summary>Checks each BGRA channel against the generated file-order bytes.</summary>
    /// <param name="source">The stored RGBA rows.</param>
    /// <param name="output">The top-down BGRA bytes.</param>
    /// <param name="rowBytes">The bytes in each row.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="topDown">The file's row orientation.</param>
    /// <returns>Whether each colour and alpha byte matched.</returns>
    private static bool MatchesBlueGreenRedAlphaRows(ReadOnlySpan<byte> source, ReadOnlySpan<byte> output, int rowBytes, int height, bool topDown)
    {
        for (var y = 0; y < height; y++)
        {
            var row = source.Slice((topDown ? y : height - 1 - y) * rowBytes, rowBytes);
            var target = output.Slice(y * rowBytes, rowBytes);
            for (var x = 0; x < rowBytes; x += ImageSize.PixelBytes)
            {
                const int Blue = ImageSize.PixelBytes - 2;
                const int AlphaIndex = ImageSize.PixelBytes - 1;
                if (target[x] != row[x + Blue] || target[x + 1] != row[x + 1] || target[x + Blue] != row[x] || target[x + AlphaIndex] != row[x + AlphaIndex])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Writes the expected channel order directly from the BGR bytes.</summary>
    /// <param name="source">The row in BGR or BGRX format.</param>
    /// <param name="destination">The reference RGBA pixels.</param>
    /// <param name="stride">The bytes per stored pixel.</param>
    private static void GenerateBlueGreenRedReference(ReadOnlySpan<byte> source, Span<byte> destination, int stride)
    {
        const int Red = 2;
        const int AlphaIndex = 3;
        while (!destination.IsEmpty)
        {
            destination[0] = source[Red];
            destination[1] = source[1];
            destination[Red] = source[0];
            destination[AlphaIndex] = byte.MaxValue;
            source = source[stride..];
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Exercises every one-bit change to a seed without allowing large output buffers.</summary>
    /// <param name="source">The mutable input bytes.</param>
    /// <param name="buffer">The reusable output and canary bytes.</param>
    /// <param name="asFile">Whether the input includes a BMP file header.</param>
    /// <param name="cancellationToken">Cancels mutation and decoding.</param>
    /// <returns>The offset of the first mutation that altered a canary, or -1 if none did.</returns>
    private static int FindMutationWithOutOfBoundsWrite(byte[] source, byte[] buffer, bool asFile, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < source.Length; offset++)
        {
            var original = source[offset];
            for (var bit = 0; bit < BmpHeader.IndexDepth; bit++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                source[offset] = (byte)(original ^ (1 << bit));
                if (!CheckMutation(source, buffer, asFile, cancellationToken))
                {
                    return offset;
                }
            }

            source[offset] = original;
        }

        return -1;
    }

    /// <summary>Runs a mutated image through its decoder and checks both guard areas.</summary>
    /// <param name="source">The mutated input bytes.</param>
    /// <param name="buffer">The reusable output and canary bytes.</param>
    /// <param name="asFile">Whether the input includes a BMP file header.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>Whether the decoder left both guard areas untouched.</returns>
    private static bool CheckMutation(ReadOnlyMemory<byte> source, Span<byte> buffer, bool asFile, CancellationToken cancellationToken)
    {
        const int Guard = sizeof(uint);
        buffer.Fill(FuzzCanary);
        var outputEnd = Guard;
        try
        {
            var size = asFile ? BmpImages.GetSize(source.Span, cancellationToken) : BmpImages.GetDibSize(source.Span, cancellationToken);
            if (size.Width <= FuzzDimension && size.Height <= FuzzDimension)
            {
                outputEnd += size.RedGreenBlueAlphaByteCount;
                DecodeMutation(source, buffer[Guard..outputEnd], asFile, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // Either error is an expected result of changing the encoded bytes.
        }

        return buffer[..Guard].IndexOfAnyExcept(FuzzCanary) == -1 && buffer[outputEnd..].IndexOfAnyExcept(FuzzCanary) == -1;
    }

    /// <summary>Invokes the public decoder on input with bounded dimensions.</summary>
    /// <param name="source">The mutated input bytes.</param>
    /// <param name="output">The sized output span between the canaries.</param>
    /// <param name="asFile">Whether the input includes a BMP file header.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeMutation(ReadOnlyMemory<byte> source, Span<byte> output, bool asFile, CancellationToken cancellationToken) =>
        _ = asFile ? BmpImages.Decode(source, output, cancellationToken) : BmpImages.DecodeDib(source, output, cancellationToken);

    /// <summary>Decodes a DIB to packed indices to check malformed inputs.</summary>
    /// <param name="source">The DIB being tested.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeIndexedDib(byte[] source, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenIndexedDib(source, cancellationToken);
        image.Decode(new byte[image.ByteCount], cancellationToken);
    }
}
