// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR encoder against Annex A syntax and its DC-only pixel contract.</summary>
public sealed class JpegXrEncoderTests
{
    /// <summary>The local width and height of one DC-only macroblock.</summary>
    private const int BlockEdge = 16;

    /// <summary>Checks the wrapper, codestream header and padded zero average symbols for one mid-gray pixel.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MidGrayPixel_MatchesAnnexAAndTileBytes(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        JpegXrEncoder.Encode(Convert.FromHexString("80808000"), new(1, 1), writer, cancellationToken);

        // Annex A's six entries point to a 30-byte codestream. The tile has the 10 joint
        // presence code, three eight-bit zeros and six zero alignment bits.
        const string Expected = "4949BC011800000024C3DD6F034EFE4BB1853D77768DC90D0600"
            + "01BC0100100000000800000080BC0400010000000100000081BC04000100000001000000"
            + "C0BC04000100000066000000C1BC0400010000001E000000C4BC0100010000000300000000000000"
            + "574D50484F544F0011008071000000006300800000000000010080000000";
        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(Expected);
    }

    /// <summary>Checks the rounded channel averages of a cropped block and the opaque output alpha.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoDifferentPixels_WritesTheirOpaqueAverage(CancellationToken cancellationToken)
    {
        const int Width = 2;
        var size = new ImageSize(Width, 1);
        var source = Convert.FromHexString("0A3264001564FFFF");
        var writer = new ArrayBufferWriter<byte>();
        JpegXrEncoder.Encode(source, size, writer, cancellationToken);
        var output = new byte[source.Length];
        await Assert.That(JpegXrImage.Decode(writer.WrittenSpan, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("104BB2FF104BB2FF");
    }

    /// <summary>Verifies exact RGB reconstruction of flat blocks over generated colors, sizes and partial edges.</summary>
    /// <param name="cancellationToken">Cancels sampling and both codecs.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedFlatBlocks_RoundtripsOpaqueRedGreenBlue(CancellationToken cancellationToken)
    {
        const int Trials = 64;
        const int MaximumWidth = 289;
        const int MaximumHeight = 49;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var images = sizes.SelectMany(static size =>
            Gen.Byte.Array[BlockCount(size) * ImageSize.PixelBytes].Select(palette => new BlockImage(size, palette)));
        await images.SampleAsync(image => CheckRoundtripAsync(image, cancellationToken), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Checks that a long row uses an extended T.832 dimension without wrapping at 16 bits.</summary>
    /// <param name="cancellationToken">Cancels encoding and header parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_WideImage_PreservesExtendedWidth(CancellationToken cancellationToken)
    {
        const int Width = ushort.MaxValue + 2;
        var size = new ImageSize(Width, 1);
        var writer = new ArrayBufferWriter<byte>();
        JpegXrEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, writer, cancellationToken);
        await Assert.That(JpegXrImage.GetSize(writer.WrittenSpan, cancellationToken)).IsEqualTo(size);
    }

    /// <summary>Checks that cancellation does not commit any file bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var writer = new ArrayBufferWriter<byte>();
        var input = new byte[ImageSize.PixelBytes];
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => JpegXrEncoder.Encode(input, new(1, 1), writer, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Counts the visible macroblocks including partial edge blocks.</summary>
    /// <param name="size">The image dimensions in pixels.</param>
    /// <returns>The number of independently generated colors.</returns>
    private static int BlockCount(ImageSize size) => Blocks(size.Width) * Blocks(size.Height);

    /// <summary>Rounds a positive pixel extent up to whole macroblocks.</summary>
    /// <param name="length">The visible width or height.</param>
    /// <returns>The number of macroblocks across the extent.</returns>
    private static int Blocks(int length) => ((length - 1) / BlockEdge) + 1;

    /// <summary>Checks that each generated block's uniform color is preserved without alpha.</summary>
    /// <param name="image">The generated dimensions and macroblock values.</param>
    /// <param name="cancellationToken">Cancels codec operations.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task CheckRoundtripAsync(BlockImage image, CancellationToken cancellationToken)
    {
        var (size, palette) = image;
        var input = new byte[size.RedGreenBlueAlphaByteCount];
        var expected = new byte[input.Length];
        FillBlocks(size, palette, input, expected, cancellationToken);
        var writer = new ArrayBufferWriter<byte>();
        JpegXrEncoder.Encode(input, size, writer, cancellationToken);
        var output = new byte[input.Length];
        await Assert.That(JpegXrImage.Decode(writer.WrittenSpan, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Copies one generated color to every pixel in its macroblock.</summary>
    /// <param name="size">The visible image dimensions.</param>
    /// <param name="palette">One straight RGBA pixel per macroblock.</param>
    /// <param name="input">The source for the encoder.</param>
    /// <param name="expected">The expected decoder output with opaque alpha.</param>
    /// <param name="cancellationToken">Cancels pixel preparation.</param>
    private static void FillBlocks(ImageSize size, ReadOnlySpan<byte> palette, Span<byte> input, Span<byte> expected, CancellationToken cancellationToken)
    {
        var columns = Blocks(size.Width);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rowBlock = (row / BlockEdge) * columns;
            for (var column = 0; column < size.Width; column++)
            {
                var offset = ((row * size.Width) + column) * ImageSize.PixelBytes;
                var sample = (rowBlock + (column / BlockEdge)) * ImageSize.PixelBytes;
                palette.Slice(sample, ImageSize.PixelBytes).CopyTo(input[offset..]);
                palette.Slice(sample, ImageSize.PixelBytes - 1).CopyTo(expected[offset..]);
                expected[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
            }
        }
    }

    /// <summary>A generated raster whose macroblocks all have a uniform color.</summary>
    /// <param name="Size">The visible image size, which may end in a partial block.</param>
    /// <param name="Palette">One straight RGBA color per macroblock in raster order.</param>
    private sealed record BlockImage(ImageSize Size, byte[] Palette);
}
