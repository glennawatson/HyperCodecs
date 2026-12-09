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

/// <summary>Checks packed TIFF output against source samples and independent reference pixels.</summary>
public sealed class TiffRasterTests
{
    /// <summary>The number of columns in the three-sample grayscale fixtures.</summary>
    private const int GrayWidth = 3;

    /// <summary>The TIFF fill order that puts the lowest bit first.</summary>
    private const ushort LowBitFirst = 2;

    /// <summary>A 16-bit unsigned sample.</summary>
    private const ushort WordBits = 16;

    /// <summary>The byte count of an RGB24 pixel.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The untouched suffix of a caller-owned buffer.</summary>
    private const byte Canary = 0xA5;

    /// <summary>A one-pixel TIFF with four interleaved eight-bit cyan-magenta-yellow-black ink samples.</summary>
    private const string CyanMagentaYellowBlack =
        "49492A00080000000900"
        + "00010400010000000100000001010400010000000100000002010300040000007A000000"
        + "030103000100000001000000060103000100000005000000110104000100000082000000"
        + "150103000100000004000000160104000100000001000000170104000100000004000000"
        + "00000000080008000800080000408080";

    /// <summary>A separated 16-bit TIFF whose low bytes would change the rounded ink values.</summary>
    private const string CyanMagentaYellowBlack16 =
        "49492A00080000000900"
        + "00010400010000000100000001010400010000000100000002010300040000007A000000"
        + "030103000100000001000000060103000100000005000000110104000100000082000000"
        + "150103000100000004000000160104000100000001000000170104000100000008000000"
        + "000000001000100010001000FF01FF81FFFEFF80";

    /// <summary>A one-bit indexed TIFF with two colours stored as three planes of 16-bit map values.</summary>
    private const string Palette =
        "49492A00080000000900"
        + "000104000100000002000000010104000100000001000000020103000100000001000000"
        + "030103000100000001000000060103000100000003000000110104000100000086000000"
        + "16010400010000000100000017010400010000000100000040010300060000007A000000"
        + "00000000001100AA002200BB003300CC40";

    /// <summary>A one-pixel 16-bit TIFF with straight alpha following red-green-blue.</summary>
    private const string RedGreenBlueAlpha16 =
        "49492A00080000000A00"
        + "000104000100000001000000010104000100000001000000020103000400000086000000"
        + "03010300010000000100000006010300010000000200000011010400010000008E000000"
        + "150103000100000004000000160104000100000001000000170104000100000008000000"
        + "520103000100000002000000000000001000100010001000FF01FF02FF03FF04";

    /// <summary>Checks black and white polarity, packed fill order, compression, and 16-to-8-bit rounding.</summary>
    /// <param name="bits">The stored sample precision.</param>
    /// <param name="compression">The TIFF compression identifier.</param>
    /// <param name="photo">The TIFF grayscale polarity.</param>
    /// <param name="fill">The stored bit order.</param>
    /// <param name="encoded">The strip payload as hexadecimal bytes.</param>
    /// <param name="pixels">The expected black-is-zero output bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(8, TiffEncodingCompression.Uncompressed, 1, 1, "0040FF", "0040FF")]
    [Arguments(8, TiffEncodingCompression.Uncompressed, 0, LowBitFirst, "FF0100", "007FFF")]
    [Arguments(8, TiffEncodingCompression.PackBits, 0, 1, "02FF8000", "007FFF")]
    [Arguments(8, TiffEncodingCompression.PackBits, 0, LowBitFirst, "40FF0100", "007FFF")]
    [Arguments(4, TiffEncodingCompression.Uncompressed, 1, 1, "17F0", "1177FF")]
    [Arguments(4, TiffEncodingCompression.Uncompressed, 0, 1, "17FF", "EE8800")]
    [Arguments(WordBits, TiffEncodingCompression.Uncompressed, 1, 1, "FF7F0080FFFF", "7F80FF")]
    public async Task DecodeGray_DeclaredLayout_MatchesReference(
        ushort bits,
        TiffEncodingCompression compression,
        ushort photo,
        ushort fill,
        string encoded,
        string pixels,
        CancellationToken cancellationToken)
    {
        var file = GrayStrip(Convert.FromHexString(encoded), new(GrayWidth, 1), bits, (uint)compression, photo, fill);
        var raster = TiffImages.OpenRaster(file, 0, cancellationToken);
        var format = raster.Format;
        var stride = raster.RowBytes;
        var output = new byte[raster.ByteCount + 1];
        output[^1] = Canary;
        raster.Decode(output, cancellationToken);

        await Assert.That(format).IsEqualTo(TiffRasterFormat.Gray8);
        await Assert.That(stride).IsEqualTo(GrayWidth);
        await Assert.That(Convert.ToHexString(output.AsSpan(0, output.Length - 1))).IsEqualTo(pixels);
        await Assert.That(output[^1]).IsEqualTo(Canary);
    }

    /// <summary>Truncates grayscale before applying the output polarity.</summary>
    /// <param name="photometric">Whether the file uses white or black as zero.</param>
    /// <param name="expected">The expected Gray8 bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending output assertion.</returns>
    [Test]
    [Arguments((ushort)TiffPhotometric.WhiteIsZero, "FE0000")]
    [Arguments((ushort)TiffPhotometric.BlackIsZero, "01FFFF")]
    public async Task DecodeGray16_Truncate_KeepsHighBytes(ushort photometric, string expected, CancellationToken cancellationToken)
    {
        var file = GrayStrip([0xFF, 0x01, 0x00, 0xFF, 0x80, 0xFF], new(GrayWidth, 1), WordBits, TiffCompression.Uncompressed, photometric, 1);
        var raster = TiffImages.OpenRaster(file, 0, TiffRasterConversion.Truncate, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Checks buffered Deflate conversion from a stack-backed TIFF at a nonzero offset.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending sample assertion.</returns>
    [Test]
    public async Task DecodeBorrowed_Gray16Deflate_KeepsHighBytes(CancellationToken cancellationToken)
    {
        const int Width = 1_024;
        const int Height = 4;
        const int SourceOffset = 7;
        const int StackBytes = 512;
        const byte Sample = 0xB7;
        var samples = new byte[Width * Height * sizeof(ushort)];
        Array.Fill(samples, Sample);
        await using var compressed = new MemoryStream();
        await using (var encoder = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            await encoder.WriteAsync(samples, cancellationToken);
        }

        var file = GrayStrip(compressed.GetBuffer().AsSpan(0, (int)compressed.Length), new(Width, Height), WordBits, (uint)TiffEncodingCompression.Deflate, (ushort)TiffPhotometric.BlackIsZero, 1);
        Span<byte> storage = stackalloc byte[StackBytes];
        var borrowed = storage.Slice(SourceOffset, file.Length);
        file.CopyTo(borrowed);
        var raster = TiffImages.OpenRasterSpan(borrowed, 0, TiffRasterConversion.Truncate, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(output.AsSpan().IndexOfAnyExcept(Sample)).IsEqualTo(-1);
    }

    /// <summary>Preserves the high byte of all four channels when importing RGBA16 as straight BGRA32.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending channel assertion.</returns>
    [Test]
    public async Task DecodeRedGreenBlueAlpha16_Truncate_KeepsColourAndOpacityHighBytes(CancellationToken cancellationToken)
    {
        var raster = TiffImages.OpenRaster(Convert.FromHexString(RedGreenBlueAlpha16), 0, TiffRasterConversion.Truncate, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("03020104");
    }

    /// <summary>Checks that the open raster path uses packed white-is-one bilevel rows.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task DecodeBilevel_WhiteIsZero_ClearsUnusedBits(CancellationToken cancellationToken)
    {
        var file = GrayStrip([0x5F], new(GrayWidth, 1), 1, TiffCompression.Uncompressed, 0, 1);
        var raster = TiffImages.OpenRaster(file, 0, cancellationToken);
        var format = raster.Format;
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(format).IsEqualTo(TiffRasterFormat.Bilevel1);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("A0");
    }

    /// <summary>Checks native RGB24 output from big-endian planar Deflate tiles against a libtiff reference.</summary>
    /// <param name="cancellationToken">Cancels reference reads and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task DecodeRedGreenBlue24_ClippedPlanarDeflateTiles_MatchesIndependentReference(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var tiff = await File.ReadAllBytesAsync(Path.Combine(directory, "image-planar-deflate-tiled.tif"), cancellationToken);
        var png = await File.ReadAllBytesAsync(Path.Combine(directory, "image-planar-deflate-reference.png"), cancellationToken);
        var size = ImageDecoders.GetSize(png, cancellationToken);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(png, redGreenBlueAlpha, cancellationToken);
        var raster = TiffImages.OpenRaster(tiff, 0, cancellationToken);
        var format = raster.Format;
        var actualSize = raster.Size;
        var redGreenBlue = new byte[raster.ByteCount];
        raster.Decode(redGreenBlue, cancellationToken);

        await Assert.That(format).IsEqualTo(TiffRasterFormat.RedGreenBlue24);
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(MatchesRedGreenBlue(redGreenBlueAlpha, redGreenBlue)).IsTrue();
    }

    /// <summary>Checks red-green-blue output from palette and cyan-magenta-yellow-black samples without a red-green-blue-alpha conversion buffer.</summary>
    /// <param name="hex">The complete TIFF as hexadecimal bytes.</param>
    /// <param name="redGreenBlue">The expected packed red-green-blue bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(CyanMagentaYellowBlack, "7F5F3F")]
    [Arguments(Palette, "112233AABBCC")]
    public async Task DecodeRedGreenBlue24_NonRedGreenBlueSamples_MatchesReference(string hex, string redGreenBlue, CancellationToken cancellationToken)
    {
        var raster = TiffImages.OpenRaster(Convert.FromHexString(hex), 0, cancellationToken);
        var format = raster.Format;
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);

        await Assert.That(format).IsEqualTo(TiffRasterFormat.RedGreenBlue24);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(redGreenBlue);
    }

    /// <summary>Uses the selected rounding rule for cyan-magenta-yellow-black ink products that fall between byte values.</summary>
    /// <param name="conversion">The selected sample and ink conversion.</param>
    /// <param name="expected">The expected red-green-blue bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending output assertion.</returns>
    [Test]
    [Arguments(TiffRasterConversion.Nearest, "7F3F01")]
    [Arguments(TiffRasterConversion.Truncate, "7E3E00")]
    public async Task DecodeRedGreenBlue24_CyanMagentaYellowBlack_AppliesSelectedRounding(TiffRasterConversion conversion, string expected, CancellationToken cancellationToken)
    {
        var file = Convert.FromHexString(CyanMagentaYellowBlack);
        Convert.FromHexString("0181FE80").CopyTo(file.AsSpan(file.Length - ImageSize.PixelBytes));
        var raster = TiffImages.OpenRaster(file, 0, conversion, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Reduces the precision of each ink before calculating an eight-bit red-green-blue channel.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending output assertion.</returns>
    [Test]
    public async Task DecodeRedGreenBlue24_CyanMagentaYellowBlack16_TruncatesBeforeMultiplying(CancellationToken cancellationToken)
    {
        var raster = TiffImages.OpenRaster(Convert.FromHexString(CyanMagentaYellowBlack16), 0, TiffRasterConversion.Truncate, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("7E3E00");
    }

    /// <summary>Checks arbitrary ink values and strip widths against the complete per-pixel calculation.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void DecodeRedGreenBlue24_GeneratedCyanMagentaYellowBlackStrips_PreserveChannelOrder(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 89;
        const int Iterations = 128;
        Gen.SelectMany(Gen.Int[1, MaximumWidth], static width => Gen.Byte.Array[width * ImageSize.PixelBytes]).Sample(
            samples => MatchesGeneratedCyanMagentaYellowBlack(samples, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks red and blue order in straight-alpha strips for each supported byte compression.</summary>
    /// <param name="compression">The compression used by the writer.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(TiffEncodingCompression.Uncompressed)]
    [Arguments(TiffEncodingCompression.PackBits)]
    [Arguments(TiffEncodingCompression.Lzw)]
    [Arguments(TiffEncodingCompression.Deflate)]
    public async Task DecodeBlueGreenRedAlpha32_EncodedStrips_PreservesEveryChannel(TiffEncodingCompression compression, CancellationToken cancellationToken)
    {
        const int Width = 5;
        var redGreenBlueAlpha = Convert.FromHexString("123456FFA1B2C30013579B80708090201122333F");
        var writer = new ArrayBufferWriter<byte>();
        TiffImages.Encode(redGreenBlueAlpha, new(Width, 1), writer, compression, cancellationToken);
        var raster = TiffImages.OpenRaster(writer.WrittenMemory, 0, cancellationToken);
        var format = raster.Format;
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);

        await Assert.That(format).IsEqualTo(TiffRasterFormat.BlueGreenRedAlpha32);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("563412FFC3B2A1009B571380908070203322113F");
    }

    /// <summary>Converts associated colour to straight blue-green-red-alpha under both rounding rules.</summary>
    /// <param name="conversion">The selected straight-colour conversion.</param>
    /// <param name="expected">The expected visible and transparent colours.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(TiffRasterConversion.Nearest, "BF40808000000000")]
    [Arguments(TiffRasterConversion.Truncate, "BF3F7F8033221100")]
    public async Task DecodeBlueGreenRedAlpha32_AssociatedAlpha_RestoresStraightColour(TiffRasterConversion conversion, string expected, CancellationToken cancellationToken)
    {
        const int Width = 2;
        var writer = new ArrayBufferWriter<byte>();
        TiffImages.Encode(Convert.FromHexString("4020608011223300"), new(Width, 1), writer, TiffEncodingCompression.Uncompressed, cancellationToken);
        var file = writer.WrittenSpan.ToArray();
        SetAssociatedAlpha(file, cancellationToken);
        var raster = TiffImages.OpenRaster(file, 0, conversion, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Generates byte strips with arbitrary widths and tests each pixel under both polarities.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void DecodeGray8_GeneratedStrips_PreserveEverySample(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 265;
        const int Iterations = 128;
        Gen.SelectMany(Gen.Int[1, MaximumWidth], static width => Gen.Byte.Array[width]).Sample(
            samples => MatchesGeneratedGray(samples, 0, cancellationToken) && MatchesGeneratedGray(samples, 1, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks every 16-bit gray value as both big- and little-endian data.</summary>
    /// <param name="littleEndian">Whether the sample bytes are least significant first.</param>
    /// <param name="invert">Whether to convert white-is-zero samples.</param>
    /// <param name="cancellationToken">Cancels sample construction and verification.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, true)]
    public async Task DecodeGray16_EveryUnsignedValue_MatchesNormalizedRounding(bool littleEndian, bool invert, CancellationToken cancellationToken)
    {
        const int Count = ushort.MaxValue + 1;
        var samples = new byte[Count * sizeof(ushort)];
        for (var value = 0; value < Count; value++)
        {
            var target = samples.AsSpan(value * sizeof(ushort), sizeof(ushort));
            if (littleEndian)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(target, (ushort)value);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)value);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var output = new byte[Count];
        TiffGray16.Write(samples, output, littleEndian, invert);
        await Assert.That(FirstGrayMismatch(output, invert)).IsEqualTo(-1);
        TiffGray16.WriteHighBytes(samples, output, littleEndian, invert);
        await Assert.That(FirstHighByteMismatch(output, invert)).IsEqualTo(-1);
    }

    /// <summary>Checks that a short buffer and an overlapping buffer are rejected before use.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task Decode_RejectsShortOrAliasedOutput(CancellationToken cancellationToken)
    {
        var file = GrayStrip([0, 1, byte.MaxValue], new(GrayWidth, 1), TiffSampleLayout.ByteBits, TiffCompression.Uncompressed, 1, 1);
        await Assert.That(() => TiffImages.OpenRaster(file, 0, cancellationToken).Decode([], cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TiffImages.OpenRaster(file, 0, cancellationToken).Decode(file, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => default(TiffRaster).Decode([], cancellationToken)).Throws<InvalidOperationException>();
        await Assert.That(default(TiffRaster).RowBytes).IsEqualTo(0);
    }

    /// <summary>Checks that a mask or JPEG page reports the packed raster limitation before reading its pixels.</summary>
    /// <param name="bits">The sample precision.</param>
    /// <param name="compression">The declared compression.</param>
    /// <param name="photo">The declared photometric interpretation.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(1, TiffCompression.Uncompressed, (ushort)TiffPhotometric.Mask)]
    [Arguments(8, TiffCompression.Jpeg, (ushort)TiffPhotometric.BlackIsZero)]
    public async Task OpenRaster_PageRequiresDifferentColourDecoder_Throws(ushort bits, uint compression, ushort photo, CancellationToken cancellationToken)
    {
        var file = GrayStrip([0], new(GrayWidth, 1), bits, compression, photo, 1);
        await Assert.That(() => TiffImages.OpenRaster(file, 0, cancellationToken).RowBytes).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a page layout that would require more than a single packed span.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task OpenRaster_ByteCountExceedsSpan_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int Height = 2;
        var file = GrayStrip([0], new(int.MaxValue, Height), TiffSampleLayout.ByteBits, TiffCompression.Uncompressed, 1, 1);
        await Assert.That(() => TiffImages.OpenRaster(file, 0, cancellationToken).ByteCount).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an undefined conversion before reading the TIFF directory.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pending argument assertion.</returns>
    [Test]
    public async Task OpenRaster_InvalidConversion_ThrowsArgumentOutOfRange(CancellationToken cancellationToken) =>
        await Assert.That(() => TiffImages.OpenRaster(ReadOnlyMemory<byte>.Empty, 0, (TiffRasterConversion)(-1), cancellationToken).RowBytes)
            .Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks a Zstandard strip through the in-memory and seekable TIFF readers.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The exact raster assertions.</returns>
    [Test]
    public async Task Decode_ZstandardGrayStrip_MatchesSeekableReader(CancellationToken cancellationToken)
    {
        const int Width = 16;
        const int Height = 8;
        const uint ZstandardCompression = 50_000;
        const uint GrayChannels = 0x00010101;
        const uint OpaqueAlpha = 0xFF000000;
        var size = new ImageSize(Width, Height);
        var payload = Convert.FromHexString("28B52FFD24805D000020259943FF0100F9D41101228A7C96");
        var source = GrayStrip(payload, size, TiffSampleLayout.ByteBits, ZstandardCompression, 1, 1);
        var memory = new byte[size.RedGreenBlueAlphaByteCount];
        var streamed = new byte[memory.Length];
        await using var stream = new MemoryStream(source, false);
        await Assert.That(TiffImages.Decode(source, 0, memory, cancellationToken)).IsEqualTo(size);
        await Assert.That(await TiffStreams.DecodeAsync(stream, streamed, cancellationToken)).IsEqualTo(size);
        await Assert.That(streamed.AsSpan().SequenceEqual(memory)).IsTrue();
        byte[] samples = [0x25, 0x99, 0x43, 0xFF];
        var expected = new byte[memory.Length];
        for (var offset = 0; offset < memory.Length; offset += ImageSize.PixelBytes)
        {
            var gray = samples[(offset / ImageSize.PixelBytes) % samples.Length] * GrayChannels;
            BinaryPrimitives.WriteUInt32LittleEndian(expected.AsSpan(offset), gray | OpaqueAlpha);
        }

        await Assert.That(memory.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Finds the first value that differs from rounding the normalized sample.</summary>
    /// <param name="output">The decoded sequence of all possible gray values.</param>
    /// <param name="invert">Whether the source was white-is-zero.</param>
    /// <returns>The failing input or -1 if all matched.</returns>
    private static int FirstGrayMismatch(ReadOnlySpan<byte> output, bool invert)
    {
        const int HalfRange = ushort.MaxValue / sizeof(ushort);
        for (var value = 0; value < output.Length; value++)
        {
            var expected = ((value * byte.MaxValue) + HalfRange) / ushort.MaxValue;
            if (output[value] != (invert ? byte.MaxValue - expected : expected))
            {
                return value;
            }
        }

        return -1;
    }

    /// <summary>Finds the first gray sample whose high byte was not preserved.</summary>
    /// <param name="output">The decoded sequence of all gray values.</param>
    /// <param name="invert">Whether the source was white-is-zero.</param>
    /// <returns>The failing input or -1 if all matched.</returns>
    private static int FirstHighByteMismatch(ReadOnlySpan<byte> output, bool invert)
    {
        const int ValuesPerHighByte = byte.MaxValue + 1;
        for (var value = 0; value < output.Length; value++)
        {
            var expected = value / ValuesPerHighByte;
            if (output[value] != (invert ? byte.MaxValue - expected : expected))
            {
                return value;
            }
        }

        return -1;
    }

    /// <summary>Builds a one-strip TIFF with a specified on-wire grayscale payload.</summary>
    /// <param name="encoded">The complete strip payload.</param>
    /// <param name="size">The logical page dimensions.</param>
    /// <param name="bits">The number of bits per sample.</param>
    /// <param name="compression">The TIFF compression identifier.</param>
    /// <param name="photo">The photometric tag value.</param>
    /// <param name="fill">The fill-order tag value.</param>
    /// <returns>The classic TIFF bytes.</returns>
    private static byte[] GrayStrip(ReadOnlySpan<byte> encoded, ImageSize size, ushort bits, uint compression, ushort photo, ushort fill)
    {
        const uint Signature = 0x002A4949;
        const int DirectoryOffset = sizeof(ulong);
        const ushort Entries = 9;
        const int DataOffset = DirectoryOffset + sizeof(ushort) + (Entries * ClassicTiffFields.EntryBytes) + sizeof(uint);
        var file = new byte[DataOffset + encoded.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Signature);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(sizeof(uint)), DirectoryOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(DirectoryOffset), Entries);
        var entry = file.AsSpan(DirectoryOffset + sizeof(ushort));
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Width, TiffFieldType.Long, 1, (uint)size.Width);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Height, TiffFieldType.Long, 1, (uint)size.Height);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.BitsPerSample, TiffFieldType.Short, 1, bits);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Compression, TiffFieldType.Short, 1, compression);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.Photometric, TiffFieldType.Short, 1, photo);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.FillOrder, TiffFieldType.Short, 1, fill);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.StripOffsets, TiffFieldType.Long, 1, DataOffset);
        entry = ClassicTiffFields.WriteEntry(entry, TiffTag.RowsPerStrip, TiffFieldType.Long, 1, (uint)size.Height);
        _ = ClassicTiffFields.WriteEntry(entry, TiffTag.StripByteCounts, TiffFieldType.Long, 1, (uint)encoded.Length);
        encoded.CopyTo(file.AsSpan(DataOffset));
        return file;
    }

    /// <summary>Checks the packed output against the original unsigned gray samples.</summary>
    /// <param name="samples">The raw samples.</param>
    /// <param name="photo">The TIFF grayscale polarity.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether all output bytes have the expected polarity.</returns>
    private static bool MatchesGeneratedGray(byte[] samples, ushort photo, CancellationToken cancellationToken)
    {
        var file = GrayStrip(samples, new(samples.Length, 1), TiffSampleLayout.ByteBits, TiffCompression.Uncompressed, photo, 1);
        var raster = TiffImages.OpenRaster(file, 0, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        var exclusiveOr = photo == 0 ? byte.MaxValue : 0;
        for (var index = 0; index < samples.Length; index++)
        {
            if (output[index] != (samples[index] ^ exclusiveOr))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks both precision rules on a generated uncompressed cyan-magenta-yellow-black strip.</summary>
    /// <param name="samples">Four ink bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every converted channel matches.</returns>
    private static bool MatchesGeneratedCyanMagentaYellowBlack(ReadOnlySpan<byte> samples, CancellationToken cancellationToken)
    {
        const int DirectoryOffset = sizeof(ulong);
        const int StripLengthEntry = 8;
        var width = samples.Length / ImageSize.PixelBytes;
        var template = Convert.FromHexString(CyanMagentaYellowBlack);
        var headerLength = template.Length - ImageSize.PixelBytes;
        var file = new byte[headerLength + samples.Length];
        template.AsSpan(0, headerLength).CopyTo(file);
        var entries = file.AsSpan(DirectoryOffset + sizeof(ushort));
        _ = ClassicTiffFields.WriteEntry(entries, TiffTag.Width, TiffFieldType.Long, 1, (uint)width);
        _ = ClassicTiffFields.WriteEntry(entries[(StripLengthEntry * ClassicTiffFields.EntryBytes)..], TiffTag.StripByteCounts, TiffFieldType.Long, 1, (uint)samples.Length);
        samples.CopyTo(file.AsSpan(headerLength));

        var raster = TiffImages.OpenRaster(file, 0, TiffRasterConversion.Truncate, cancellationToken);
        var redGreenBlue = new byte[raster.ByteCount];
        raster.Decode(redGreenBlue, cancellationToken);
        if (!MatchesInk(samples, redGreenBlue, truncate: true))
        {
            return false;
        }

        TiffImages.OpenRaster(file, 0, cancellationToken).Decode(redGreenBlue, cancellationToken);
        return MatchesInk(samples, redGreenBlue, truncate: false);
    }

    /// <summary>Compares each red-green-blue value with a reference calculation from the encoded ink samples.</summary>
    /// <param name="cyanMagentaYellowBlack">The original interleaved ink bytes.</param>
    /// <param name="redGreenBlue">The packed red-green-blue raster.</param>
    /// <param name="truncate">Whether the products are truncated without a rounding bias.</param>
    /// <returns>Whether the three channels of every pixel agree.</returns>
    private static bool MatchesInk(ReadOnlySpan<byte> cyanMagentaYellowBlack, ReadOnlySpan<byte> redGreenBlue, bool truncate)
    {
        const int ExistingBias = 128;
        var bias = truncate ? 0 : ExistingBias;
        for (var offset = 0; offset < redGreenBlue.Length; offset += RedGreenBlueBytes)
        {
            var light = byte.MaxValue - (decimal)cyanMagentaYellowBlack[RedGreenBlueBytes];
            for (var channel = 0; channel < RedGreenBlueBytes; channel++)
            {
                var ink = byte.MaxValue - cyanMagentaYellowBlack[channel];
                if (redGreenBlue[offset + channel] != (byte)(((light * ink) + bias) / byte.MaxValue))
                {
                    return false;
                }
            }

            cyanMagentaYellowBlack = cyanMagentaYellowBlack[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Compares every packed red-green-blue triplet with its independent red-green-blue-alpha reference.</summary>
    /// <param name="reference">The independent reference rendered as red-green-blue-alpha.</param>
    /// <param name="redGreenBlue">The decoded RGB24 pixels.</param>
    /// <returns>Whether the red-green-blue channels agree.</returns>
    private static bool MatchesRedGreenBlue(ReadOnlySpan<byte> reference, ReadOnlySpan<byte> redGreenBlue)
    {
        while (!redGreenBlue.IsEmpty)
        {
            if (!reference[..RedGreenBlueBytes].SequenceEqual(redGreenBlue[..RedGreenBlueBytes]))
            {
                return false;
            }

            reference = reference[ImageSize.PixelBytes..];
            redGreenBlue = redGreenBlue[RedGreenBlueBytes..];
        }

        return true;
    }

    /// <summary>Changes a writer-produced classic TIFF to declare associated alpha.</summary>
    /// <param name="file">The owned little-endian TIFF bytes.</param>
    /// <param name="cancellationToken">Cancels reading the directory.</param>
    /// <exception cref="InvalidDataException">The encoder did not write the alpha declaration.</exception>
    private static void SetAssociatedAlpha(Span<byte> file, CancellationToken cancellationToken)
    {
        var directory = TiffDirectoryReader.ReadPage(file, 0, cancellationToken);
        var entries = file[directory.EntriesOffset..];
        for (var index = 0; index < directory.EntryCount; index++, entries = entries[ClassicTiffFields.EntryBytes..])
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(entries) != (ushort)TiffTag.ExtraSamples)
            {
                continue;
            }

            _ = ClassicTiffFields.WriteEntry(entries, TiffTag.ExtraSamples, TiffFieldType.Short, 1, 1);
            return;
        }

        throw new InvalidDataException("The encoded fixture has no ExtraSamples tag.");
    }
}
