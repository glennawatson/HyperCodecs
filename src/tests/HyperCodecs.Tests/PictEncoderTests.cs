// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Pict;

namespace HyperCodecs.Tests;

/// <summary>Checks the QuickDraw file layout and opaque RGB round trips.</summary>
public sealed class PictEncoderTests
{
    /// <summary>The length of the standalone file's zero preamble.</summary>
    private const int PreambleBytes = 512;

    /// <summary>The offset of the first scan line after the fixed DirectBitsRect operands.</summary>
    private const int RasterOffset = 634;

    /// <summary>The alpha bits of one little-endian RGBA pixel.</summary>
    private const uint OpaqueAlpha = 0xFF000000;

    /// <summary>The exact extended-version resource for two samples and its rectangular clip.</summary>
    private const string TwoPixelResource =
        "00000000000000010002"
        + "001102FF0C00FFFE00000048000000480000000000000001000200000000"
        + "0001000A0000000000010002"
        + "009A000000FF80080000000000010002000000040000000000480000004800000010002000030008"
        + "000000000000000000000000"
        + "000000000001000200000000000100020000"
        + "090111AA0122BB0133CC00FF";

    /// <summary>Checks the 512-byte preamble, extended header, clip, PixMap and PackBits records against Apple Appendix A.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoPixelsWithAlpha_WritesExactPict(CancellationToken cancellationToken)
    {
        const int Width = 2;
        var output = new ArrayBufferWriter<byte>();
        PictEncoder.Encode(Convert.FromHexString("11223300AABBCC80"), new(Width, 1), output, cancellationToken);

        await Assert.That(output.WrittenSpan[..PreambleBytes].IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
        await Assert.That(Convert.ToHexString(output.WrittenSpan[PreambleBytes..])).IsEqualTo(TwoPixelResource);
    }

    /// <summary>Checks the raw pixel layout for a PixMap stride below eight bytes.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_SingleColumn_WritesPaddedRedGreenBlueWithoutLengthPrefix(CancellationToken cancellationToken)
    {
        const int PackingOffset = 582;
        var output = new ArrayBufferWriter<byte>();
        PictEncoder.Encode(Convert.FromHexString("194DC240"), new(1, 1), output, cancellationToken);

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(output.WrittenSpan[PackingOffset..])).IsEqualTo((ushort)1);
        await Assert.That(Convert.ToHexString(output.WrittenSpan[RasterOffset..])).IsEqualTo("00194DC200FF");
    }

    /// <summary>Checks repeat packets and the zero pad before the word-aligned EndPic opcode.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OddRasterLength_PadsBeforeEndPicture(CancellationToken cancellationToken)
    {
        const int Width = 3;
        var output = new ArrayBufferWriter<byte>();
        PictEncoder.Encode(Convert.FromHexString("112233FF11445501116677B2"), new(Width, 1), output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan[RasterOffset..])).IsEqualTo("0AFE1102224466023355770000FF");
    }

    /// <summary>Checks that the row-length field width depends on unpacked rowBytes, not compressed length.</summary>
    /// <param name="width">The pixel width on either side of the field-width transition.</param>
    /// <param name="expected">The row count, PackBits data, padding and EndPic opcode.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(62, "06C300C300C3000000FF")]
    [Arguments(63, "0006C200C200C20000FF")]
    public async Task Encode_StrideAround250Bytes_UsesCorrectLengthField(int width, string expected, CancellationToken cancellationToken)
    {
        var size = new ImageSize(width, 1);
        var output = new ArrayBufferWriter<byte>();
        PictEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan[RasterOffset..])).IsEqualTo(expected);
    }

    /// <summary>Checks that sampled scan lines preserve RGB and decode opaque, including transparent source pixels.</summary>
    /// <param name="cancellationToken">Cancels sampling and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRedGreenBlueAlpha_PreservesRedGreenBlueAndDiscardsAlpha(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 197;
        const int MaximumHeight = 7;
        const int Count = 128;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(raster => AssertRoundTripAsync(raster, cancellationToken), seed: Seed, iter: Count, threads: 1);
    }

    /// <summary>Checks that dimensions exceeding either QuickDraw field are rejected before writing.</summary>
    /// <param name="tooWide">Whether width rather than height exceeds its field.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Encode_DimensionsExceedPixMap_LeavesWriterUnchanged(bool tooWide, CancellationToken cancellationToken)
    {
        var size = tooWide ? new ImageSize(PictEncoderHeader.MaximumWidth + 1, 1) : new ImageSize(1, short.MaxValue + 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => PictEncoder.Encode(pixels, size, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a cancelled call writes no file prefix.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesWriterUnchanged()
    {
        var cancellationToken = new CancellationToken(canceled: true);
        var pixels = new byte[ImageSize.PixelBytes];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => PictEncoder.Encode(pixels, new(1, 1), output, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks opacity and RGB sample order against a generated raster.</summary>
    /// <param name="raster">The original packed RGBA image.</param>
    /// <param name="cancellationToken">Cancels codec operations.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(Raster raster, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        PictEncoder.Encode(raster.Pixels, raster.Size, output, cancellationToken);
        var redGreenBlueAlpha = new byte[raster.Pixels.Length];
        var size = PictImage.Decode(output.WrittenMemory, redGreenBlueAlpha, cancellationToken);
        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(IsOpaqueRedGreenBlue(raster.Pixels, redGreenBlueAlpha)).IsTrue();
    }

    /// <summary>Compares source RGB and checks that every output alpha sample is opaque.</summary>
    /// <param name="source">The source RGBA pixels.</param>
    /// <param name="decoded">The decoded RGBA pixels.</param>
    /// <returns>Whether the decoded image preserves colour and has no transparency.</returns>
    private static bool IsOpaqueRedGreenBlue(ReadOnlySpan<byte> source, ReadOnlySpan<byte> decoded)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            if ((BinaryPrimitives.ReadUInt32LittleEndian(source[offset..]) | OpaqueAlpha) != BinaryPrimitives.ReadUInt32LittleEndian(decoded[offset..]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated RGBA8 image.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Pixels">The packed straight-alpha pixels.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
