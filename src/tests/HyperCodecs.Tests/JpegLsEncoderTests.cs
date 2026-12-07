// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;

namespace HyperCodecs.Tests;

/// <summary>Checks exact T.87 scan bytes and sample preservation across the supported interleaves.</summary>
public sealed class JpegLsEncoderTests
{
    /// <summary>The zero row whose run code fills one FF byte.</summary>
    private const int StuffedRowWidth = 12;

    /// <summary>The widest generated row, with space for SIMD groups and a scalar tail.</summary>
    private const int MaximumWidth = 41;

    /// <summary>The tallest generated image.</summary>
    private const int MaximumHeight = 13;

    /// <summary>The number of generated images in the repeatable property.</summary>
    private const int GeneratedImages = 128;

    /// <summary>The fixed sample seed used by CsCheck.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Checks the mandatory stuffed bit and zero padding before the EOI marker.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FullRunByte_StuffsBeforeTheMarker(CancellationToken cancellationToken)
    {
        const string Expected = "FFD8FFF7000B080001000C01011100FFDA0008010100000000FF00FFD9";
        var size = new ImageSize(StuffedRowWidth, 1);
        var pixels = new byte[size.RgbaByteCount];
        MakeOpaque(pixels, gray: true);
        var writer = new ArrayBufferWriter<byte>();

        JpegLsEncoder.Encode(pixels, size, writer, cancellationToken);

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks a three-component run interruption calculated from T.87 A.7.2 and B.3.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_OneRgbSample_UsesTheSharedRunContext(CancellationToken cancellationToken)
    {
        const string Expected = "FFD8FFF70011080001000103011100021100031100FFDA000C030100020003000002006460FFD9";
        byte[] rgba = [0x01, 0x02, 0x03, 0xFF];
        var writer = new ArrayBufferWriter<byte>();

        JpegLsEncoder.Encode(rgba, new(1, 1), writer, JpegLsInterleave.Sample, cancellationToken);

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Verifies that RGB components and virtual edge prediction are preserved for each scan layout.</summary>
    /// <param name="interleave">The encoded interleave value.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((int)JpegLsInterleave.None)]
    [Arguments((int)JpegLsInterleave.Line)]
    [Arguments((int)JpegLsInterleave.Sample)]
    public async Task Encode_ScanLayout_PreservesRgb(int interleave, CancellationToken cancellationToken)
    {
        const int Width = 3;
        const int Height = 2;
        var pixels = Convert.FromHexString("100102FF000000FF0080FFFFFF2003FF808080FF000001FF");
        await CheckRoundTripAsync(new(new(Width, Height), (JpegLsInterleave)interleave, pixels, false), cancellationToken);
    }

    /// <summary>Checks that a caller cannot accidentally discard a translucent image's alpha.</summary>
    /// <param name="cancellationToken">Cancels input validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TransparentPixel_LeavesDestinationUnchanged(CancellationToken cancellationToken)
    {
        byte[] pixels = [0xAA, 0xBB, 0xCC, 0x80];
        var writer = new ArrayBufferWriter<byte>();

        await Assert.That(() => JpegLsEncoder.Encode(pixels, new(1, 1), writer, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks generated gray and RGB pixels with bounded shapes and scan layouts.</summary>
    /// <param name="cancellationToken">Cancels generation and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedOpaquePixels_RoundTripsExactly(CancellationToken cancellationToken)
    {
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var cases = sizes.SelectMany(static size => Gen.Select(
            Gen.Int[0, (int)JpegLsInterleave.Sample],
            Gen.Byte.Array[size.RgbaByteCount],
            Gen.Bool,
            (interleave, pixels, gray) => new Raster(size, (JpegLsInterleave)interleave, pixels, gray)));
        await cases.SampleAsync(raster => CheckRoundTripAsync(raster, cancellationToken), seed: Seed, iter: GeneratedImages, threads: 1);
    }

    /// <summary>Compares an encoded image's explicit size, decoded size and decoded samples against its input.</summary>
    /// <param name="raster">The generated dimensions, layout and pixels.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task CheckRoundTripAsync(Raster raster, CancellationToken cancellationToken)
    {
        MakeOpaque(raster.Pixels, raster.Gray);
        var writer = new ArrayBufferWriter<byte>();
        JpegLsEncoder.Encode(raster.Pixels, raster.Size, writer, raster.Interleave, cancellationToken);

        var pixels = new byte[raster.Size.RgbaByteCount];
        var size = JpegLsImage.Decode(writer.WrittenSpan, pixels, cancellationToken);
        await Assert.That(JpegLsImage.GetSize(writer.WrittenSpan, cancellationToken)).IsEqualTo(raster.Size);
        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(pixels.AsSpan().SequenceEqual(raster.Pixels)).IsTrue();
    }

    /// <summary>Prepares packed pixels for opaque gray or RGB encoding.</summary>
    /// <param name="pixels">The input that receives the final legal channel samples.</param>
    /// <param name="gray">Whether to give each pixel three equal colour samples.</param>
    private static void MakeOpaque(Span<byte> pixels, bool gray)
    {
        const int Blue = 2;
        const int Alpha = 3;
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            pixels[offset + Alpha] = byte.MaxValue;
            if (!gray)
            {
                continue;
            }

            pixels[offset + 1] = pixels[offset];
            pixels[offset + Blue] = pixels[offset];
        }
    }

    /// <summary>A generated JPEG-LS input and its encoding options.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Interleave">The RGB scan layout.</param>
    /// <param name="Pixels">The packed source pixels.</param>
    /// <param name="Gray">Whether all colour channels use the first sample.</param>
    private sealed record Raster(ImageSize Size, JpegLsInterleave Interleave, byte[] Pixels, bool Gray);
}
