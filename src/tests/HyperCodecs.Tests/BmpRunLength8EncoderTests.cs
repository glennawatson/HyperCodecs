// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks palette and RLE8 packet encoding against BMP file bytes and decoded pixels.</summary>
public sealed class BmpRunLength8EncoderTests
{
    /// <summary>The width of the two-row exact-byte case.</summary>
    private const int ExactWidth = 7;

    /// <summary>The height of the two-row exact-byte case.</summary>
    private const int ExactHeight = 2;

    /// <summary>Two maximum encoded runs and one trailing pixel.</summary>
    private const int LongRun = byte.MaxValue + byte.MaxValue + 1;

    /// <summary>The number of channels in each input palette entry.</summary>
    private const int PaletteStride = 3;

    /// <summary>The largest generated width, beyond the packet count limit.</summary>
    private const int MaximumWidth = 301;

    /// <summary>The largest generated height.</summary>
    private const int MaximumHeight = 7;

    /// <summary>The number of generated cases per property.</summary>
    private const int Samples = 96;

    /// <summary>BITMAPFILEHEADER, BITMAPINFOHEADER, RGBQUAD entries and two bottom-up rows.</summary>
    private const string ExpectedBmp =
        "424D580000000000000042000000"
        + "28000000070000000200000001000800010000001600000000000000000000000300000000000000"
        + "332211006655440099887700"
        + "0402020101000000"
        + "000700010200010200000000"
        + "0001";

    /// <summary>Checks bottom-up row order, reserved palette bytes, encoded runs and an odd literal packet.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MixedCommands_MatchesExactFile(CancellationToken cancellationToken)
    {
        var indices = Convert.FromHexString("0001020001020002020202010100");
        var palette = Convert.FromHexString("112233445566778899");
        var writer = new ArrayBufferWriter<byte>();

        BmpImages.EncodeRunLength8(indices, new(ExactWidth, ExactHeight), palette, writer, cancellationToken);

        await Assert.That(Convert.ToHexString(writer.WrittenSpan)).IsEqualTo(ExpectedBmp);
    }

    /// <summary>Checks that counts above 255 split into consecutive encoded runs.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LongRepeat_UsesMaximumPacketCounts(CancellationToken cancellationToken)
    {
        var indices = new byte[LongRun];
        var palette = Convert.FromHexString("AABBCC");
        var expected = Convert.FromHexString("FF00FF00010000000001");
        var writer = new ArrayBufferWriter<byte>();

        BmpRunLength8Encoder.Encode(indices, new(LongRun, 1), palette, writer, cancellationToken);

        await Assert.That(writer.WrittenSpan[^expected.Length..].SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the maximum absolute length, its zero pad, and the final one-pixel run.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MaximumLiteralRun_WritesWordAlignedPacket(CancellationToken cancellationToken)
    {
        const int Width = byte.MaxValue + 1;
        const int AbsoluteLength = sizeof(ushort) + Width;
        var indices = new byte[Width];
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            indices[pixel] = (byte)(pixel & 1);
        }

        var trailer = Convert.FromHexString("010100000001");
        var expected = new byte[AbsoluteLength + trailer.Length];
        expected[1] = byte.MaxValue;
        indices.AsSpan(0, byte.MaxValue).CopyTo(expected.AsSpan(sizeof(ushort)));
        trailer.CopyTo(expected.AsSpan(AbsoluteLength));
        var writer = new ArrayBufferWriter<byte>();

        BmpRunLength8Encoder.Encode(indices, new(Width, 1), Convert.FromHexString("000000FFFFFF"), writer, cancellationToken);

        await Assert.That(writer.WrittenSpan[^expected.Length..].SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Fuzzes valid palette sizes, raster shapes and pixel indices and checks all decoded samples.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    [Test]
    public void Encode_GeneratedPalettesAndIndices_RoundTripsExactly(CancellationToken cancellationToken)
    {
        var layouts = Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[1, MaximumHeight],
            Gen.Int[1, BmpPalette.MaximumEntries],
            static (width, height, colours) => new Layout(new(width, height), colours));
        var images = Gen.SelectMany(
            layouts,
            static layout => Gen.Select(
                Gen.Byte[(byte)0, (byte)(layout.Colours - 1)].Array[layout.Size.Width * layout.Size.Height],
                Gen.Byte.Array[layout.Colours * PaletteStride],
                (indices, palette) => new IndexedImage(layout.Size, indices, palette)));
        images.Sample(image => RoundTrips(image, cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Fuzzes absent palette entries and checks that no partial header is written.</summary>
    /// <param name="cancellationToken">Cancels generation and validation.</param>
    [Test]
    public void Encode_GeneratedMissingPaletteIndices_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        var cases = Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Byte[1, byte.MaxValue],
            static (width, colours) => new Layout(new(width, 1), colours));
        cases.Sample(layout => RejectsMissingPaletteEntry(layout, cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Verifies decoded RGBA samples against the caller's palette and index raster.</summary>
    /// <param name="input">The generated valid indexed image.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the decoder returned the declared dimensions and exact samples.</returns>
    private static bool RoundTrips(IndexedImage input, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        BmpRunLength8Encoder.Encode(input.Indices, input.Size, input.Palette, writer, cancellationToken);
        var pixels = new byte[input.Size.RedGreenBlueAlphaByteCount];
        if (BmpImages.Decode(writer.WrittenMemory, pixels, cancellationToken) != input.Size)
        {
            return false;
        }

        return MatchesPalette(pixels, input.Indices, input.Palette)
            && MatchesPackedIndices(writer.WrittenSpan, input, cancellationToken)
            && MatchesDisplay(writer.WrittenSpan, input, cancellationToken);
    }

    /// <summary>Checks that both the native index raster and its palette survive the round trip.</summary>
    /// <param name="source">The encoded BMP.</param>
    /// <param name="input">The original index raster and palette.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the decoder returns identical indices and palette bytes.</returns>
    private static bool MatchesPackedIndices(ReadOnlySpan<byte> source, IndexedImage input, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenIndexed(source, cancellationToken);
        var indices = new byte[image.ByteCount];
        var palette = new byte[image.PaletteCount * PaletteStride];
        image.Decode(indices, cancellationToken);
        image.CopyPaletteRedGreenBlue(palette, cancellationToken);
        return image.Size == input.Size && indices.AsSpan().SequenceEqual(input.Indices) && palette.AsSpan().SequenceEqual(input.Palette);
    }

    /// <summary>Compares the display raster with the input index and palette data.</summary>
    /// <param name="source">The encoded BMP.</param>
    /// <param name="input">The original indexed raster.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every pixel matches its palette entry without an opacity byte.</returns>
    private static bool MatchesDisplay(ReadOnlySpan<byte> source, IndexedImage input, CancellationToken cancellationToken)
    {
        var image = BmpImages.OpenRaster(source, cancellationToken);
        var pixels = new byte[image.ByteCount];
        image.Decode(pixels, cancellationToken);
        for (var x = 0; x < input.Indices.Length; x++)
        {
            if (!pixels.AsSpan(x * PaletteStride, PaletteStride).SequenceEqual(input.Palette.AsSpan(input.Indices[x] * PaletteStride, PaletteStride)))
            {
                return false;
            }
        }

        return image.Size == input.Size && image.Format == BmpRasterFormat.RedGreenBlue24;
    }

    /// <summary>Compares packed RGBA against an independent expansion of the input palette.</summary>
    /// <param name="pixels">The decoded pixels.</param>
    /// <param name="indices">The top-down index raster.</param>
    /// <param name="palette">The source RGB palette.</param>
    /// <returns>Whether every decoded pixel matches its opaque palette colour.</returns>
    private static bool MatchesPalette(ReadOnlySpan<byte> pixels, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> palette)
    {
        foreach (var index in indices)
        {
            var redGreenBlue = palette.Slice(index * PaletteStride, PaletteStride);
            if (!pixels[..PaletteStride].SequenceEqual(redGreenBlue) || pixels[PaletteStride] != byte.MaxValue)
            {
                return false;
            }

            pixels = pixels[ImageSize.PixelBytes..];
        }

        return true;
    }

    /// <summary>Places a missing palette entry at the end of an otherwise valid scanline.</summary>
    /// <param name="layout">The scanline width and palette size.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>Whether encoding rejected the index before requesting output.</returns>
    private static bool RejectsMissingPaletteEntry(Layout layout, CancellationToken cancellationToken)
    {
        var indices = new byte[layout.Size.Width];
        indices[^1] = (byte)layout.Colours;
        var palette = new byte[layout.Colours * PaletteStride];
        var writer = new ArrayBufferWriter<byte>();
        try
        {
            BmpRunLength8Encoder.Encode(indices, layout.Size, palette, writer, cancellationToken);
            return false;
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(indices))
        {
            return writer.WrittenCount == 0;
        }
    }

    /// <summary>Describes a generated raster and its allowed index range.</summary>
    /// <param name="Size">The generated dimensions.</param>
    /// <param name="Colours">The number of entries in the palette.</param>
    private readonly record struct Layout(ImageSize Size, int Colours);

    /// <summary>Contains a generated raster to encode.</summary>
    /// <param name="Size">The dimensions of the image.</param>
    /// <param name="Indices">The top-down palette indices.</param>
    /// <param name="Palette">The RGB palette.</param>
    private sealed record IndexedImage(ImageSize Size, byte[] Indices, byte[] Palette);
}
