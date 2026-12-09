// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks low-bit grayscale, indexed colour, and their wire representation.</summary>
public sealed class PngEncoderPackedTests
{
    /// <summary>Verifies sample order and unused bits independently of PNG colour expansion.</summary>
    /// <param name="depth">The requested grayscale depth.</param>
    /// <param name="samples">The input bytes before packing.</param>
    /// <param name="expected">The expected packed row in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels encoding and PNG validation.</param>
    /// <returns>A task that completes after comparing the complete packed row.</returns>
    [Test]
    [Arguments(PngGrayscaleDepth.One, "0001000100", "50")]
    [Arguments(PngGrayscaleDepth.Two, "0300010203", "C6C0")]
    [Arguments(PngGrayscaleDepth.Four, "0102030405", "123450")]
    [Arguments(PngGrayscaleDepth.Eight, "0102030405", "0102030405")]
    public async Task EncodeGrayscale_PartialByte_WritesHighBitsFirst(PngGrayscaleDepth depth, string samples, string expected, CancellationToken cancellationToken)
    {
        var input = Convert.FromHexString(samples);
        var output = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(input, new(input.Length, 1), input.Length, depth, interlaced: false, output, cancellationToken);
        var scanlines = PngWireSamples.Inflate(output.WrittenSpan, out var header, cancellationToken);
        await Assert.That(header.Depth).IsEqualTo(1 << (int)depth);
        PngFilters.Undo(scanlines[0], scanlines.AsSpan(1), [], 1);
        await Assert.That(Convert.ToHexString(scanlines.AsSpan(1))).IsEqualTo(expected);
    }

    /// <summary>Checks Adam7 and normal rows when a packed pass crosses the filter block boundary.</summary>
    /// <param name="depth">The selected sample depth.</param>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="cancellationToken">Cancels the round trips.</param>
    /// <returns>A task that completes after checking both scan orders.</returns>
    [Test]
    [Arguments(PngGrayscaleDepth.One, 262_171)]
    [Arguments(PngGrayscaleDepth.Two, 131_089)]
    [Arguments(PngGrayscaleDepth.Four, 65_553)]
    public async Task EncodeGrayscale_WidePaddedRows_PreservesSampleBoundaries(PngGrayscaleDepth depth, int width, CancellationToken cancellationToken)
    {
        const int Height = 5;
        const int Padding = 13;
        var size = new ImageSize(width, Height);
        var stride = width + Padding;
        var raster = RandomRaster(size, stride, (1 << (1 << (int)depth)) - 1, 0xAA45);
        await Assert.That(GrayMatches(raster, size, stride, depth, interlaced: false, cancellationToken)).IsTrue();
        await Assert.That(GrayMatches(raster, size, stride, depth, interlaced: true, cancellationToken)).IsTrue();
    }

    /// <summary>Checks palette depth thresholds, RGB ordering, and trimmed transparency.</summary>
    /// <param name="entries">The palette size.</param>
    /// <param name="bits">The smallest depth required by the palette.</param>
    /// <param name="transparent">Whether to include partially transparent entries.</param>
    /// <param name="cancellationToken">Cancels encoding, chunk parsing, and decoding.</param>
    /// <returns>A task that completes when both scan orders round-trip.</returns>
    [Test]
    [Arguments(1, 1, true)]
    [Arguments(2, 1, false)]
    [Arguments(3, 2, true)]
    [Arguments(4, 2, true)]
    [Arguments(5, 4, true)]
    [Arguments(16, 4, true)]
    [Arguments(17, 8, false)]
    [Arguments(256, 8, true)]
    public async Task EncodeIndexed_PaletteThresholds_PreservesColorAndAlpha(int entries, int bits, bool transparent, CancellationToken cancellationToken)
    {
        const int Width = 137;
        const int Height = 9;
        const int Padding = 7;
        const int Stride = Width + Padding;
        var size = new ImageSize(Width, Height);
        var indices = RandomRaster(size, Stride, entries - 1, 0xAA51);
        var palette = MakePalette(entries, transparent);
        await Assert.That(IndexedMatches(indices, size, Stride, palette, bits, interlaced: false, cancellationToken)).IsTrue();
        await Assert.That(IndexedMatches(indices, size, Stride, palette, bits, interlaced: true, cancellationToken)).IsTrue();
    }

    /// <summary>Uses generated palette sizes, pixels, and dimensions to exercise indexed packing.</summary>
    /// <param name="cancellationToken">Cancels generation and round trips.</param>
    /// <returns>A task that completes after the generated cases have been checked.</returns>
    [Test]
    public async Task EncodeIndexed_GeneratedInputs_RoundTrips(CancellationToken cancellationToken)
    {
        const int Iterations = 120;
        const int MaximumDimension = 23;
        var cases = Gen.Select(
            Gen.Int[1, MaximumDimension],
            Gen.Int[1, MaximumDimension],
            Gen.Int[1, byte.MaxValue + 1],
            Gen.Int,
            static (width, height, palette, seed) => new Sample(new(width, height), palette, seed));
        var tested = 0;
        cases.Sample(
            item =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stride = item.Size.Width + 1;
                var palette = MakePalette(item.Entries, transparent: true);
                var bits = item.Entries switch
                {
                    <= 0x02 => 1,
                    <= 0x04 => 0x02,
                    <= 0x10 => 0x04,
                    _ => 0x08,
                };
                tested++;
                return IndexedMatches(RandomRaster(item.Size, stride, item.Entries - 1, item.Seed), item.Size, stride, palette, bits, interlaced: true, cancellationToken);
            },
            seed: "0N0XIzNsQ0O2",
            iter: Iterations,
            threads: 1);
        await Assert.That(tested).IsGreaterThanOrEqualTo(Iterations);
    }

    /// <summary>Rejects out-of-range samples, malformed palettes, and invalid indices before writing.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task that completes after the invalid inputs are checked.</returns>
    [Test]
    public async Task EncodePacked_InvalidSamplesOrPalette_DoesNotWrite(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => PngEncoder.EncodeGrayscale([0x10], new(1, 1), 1, PngGrayscaleDepth.Four, interlaced: false, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngEncoder.EncodeGrayscale([0], new(1, 1), 1, (PngGrayscaleDepth)int.MaxValue, interlaced: false, output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngEncoder.EncodeIndexed([0], new(1, 1), 1, [], interlaced: false, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngEncoder.EncodeIndexed([0], new(1, 1), 1, [1, 1, 1], interlaced: false, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngEncoder.EncodeIndexed([1], new(1, 1), 1, [1, 1, 1, 1], interlaced: false, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks the actual RGBA pixels for a grayscale round trip.</summary>
    /// <param name="raster">The top-down samples and padding.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="stride">The row distance in bytes.</param>
    /// <param name="depth">The encoded sample depth.</param>
    /// <param name="interlaced">Whether to use Adam7.</param>
    /// <param name="cancellationToken">Cancels both codecs.</param>
    /// <returns>Whether the decoded image matches the scaled grayscale values.</returns>
    private static bool GrayMatches(byte[] raster, ImageSize size, int stride, PngGrayscaleDepth depth, bool interlaced, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(raster, size, stride, depth, interlaced, output, cancellationToken);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        var actualSize = ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken);
        var maximum = (1 << (1 << (int)depth)) - 1;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var gray = (byte)(raster[(y * stride) + x] * byte.MaxValue / maximum);
                const int Blue = ImageSize.PixelBytes - sizeof(ushort);
                const int Alpha = ImageSize.PixelBytes - 1;
                var pixel = decoded.AsSpan(((y * size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                if (pixel[0] != gray || pixel[1] != gray || pixel[Blue] != gray || pixel[Alpha] != byte.MaxValue)
                {
                    return false;
                }
            }
        }

        return actualSize == size;
    }

    /// <summary>Checks IHDR, palette chunks, and the decoded pixels for a palette round trip.</summary>
    /// <param name="indices">One palette index per active pixel.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="stride">The row distance in bytes.</param>
    /// <param name="palette">The input RGB and alpha bytes.</param>
    /// <param name="bits">The expected encoded bit depth.</param>
    /// <param name="interlaced">Whether to use Adam7.</param>
    /// <param name="cancellationToken">Cancels both codecs.</param>
    /// <returns>Whether the output chunks and decoded pixels match.</returns>
    private static bool IndexedMatches(byte[] indices, ImageSize size, int stride, byte[] palette, int bits, bool interlaced, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeIndexed(indices, size, stride, palette, interlaced, output, cancellationToken);
        var png = output.WrittenSpan;
        var position = PngWireSamples.SignatureLength;
        var header = PngHeader.Read(PngChunk.Read(png, ref position, cancellationToken).Data(png));
        if (header.Color != PngHeader.Indexed || header.Depth != bits || header.Interlaced != interlaced || !PaletteMatches(png, position, palette, cancellationToken))
        {
            return false;
        }

        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        var actualSize = ImageDecoders.Decode(output.WrittenMemory, decoded, cancellationToken);
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var color = indices[(y * stride) + x] * ImageSize.PixelBytes;
                var pixel = ((y * size.Width) + x) * ImageSize.PixelBytes;
                if (!decoded.AsSpan(pixel, ImageSize.PixelBytes).SequenceEqual(palette.AsSpan(color, ImageSize.PixelBytes)))
                {
                    return false;
                }
            }
        }

        return actualSize == size;
    }

    /// <summary>Checks palette order and that opaque trailing alpha entries were omitted.</summary>
    /// <param name="png">The encoded PNG.</param>
    /// <param name="position">The offset immediately after IHDR.</param>
    /// <param name="palette">The original RGBA palette.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>Whether the palette chunks match the input.</returns>
    private static bool PaletteMatches(ReadOnlySpan<byte> png, int position, ReadOnlySpan<byte> palette, CancellationToken cancellationToken)
    {
        const int RedGreenBlue = ImageSize.PixelBytes - 1;
        var chunk = PngChunk.Read(png, ref position, cancellationToken);
        var redGreenBlue = chunk.Data(png);
        if (chunk.Type != PngChunk.Palette || redGreenBlue.Length != (palette.Length / ImageSize.PixelBytes) * RedGreenBlue)
        {
            return false;
        }

        var lastAlpha = 0;
        for (var index = 0; index < palette.Length / ImageSize.PixelBytes; index++)
        {
            var pixel = palette.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            if (!redGreenBlue.Slice(index * RedGreenBlue, RedGreenBlue).SequenceEqual(pixel[..RedGreenBlue]))
            {
                return false;
            }

            if (pixel[RedGreenBlue] != byte.MaxValue)
            {
                lastAlpha = index + 1;
            }
        }

        chunk = PngChunk.Read(png, ref position, cancellationToken);
        return lastAlpha == 0 ? chunk.Type == PngChunk.ImageData : chunk.Type == PngChunk.Transparency && chunk.Length == lastAlpha;
    }

    /// <summary>Builds strided sample rows with separately chosen padding bytes.</summary>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="stride">The row distance in bytes.</param>
    /// <param name="maximum">The largest valid active sample.</param>
    /// <param name="seed">The random seed.</param>
    /// <returns>The strided byte samples without padding after the last row.</returns>
    private static byte[] RandomRaster(ImageSize size, int stride, int maximum, int seed)
    {
        var pixels = new byte[((size.Height - 1) * stride) + size.Width];
        pixels.AsSpan().Fill(byte.MaxValue);
        var random = new SeededRandom(seed);
        for (var y = 0; y < size.Height; y++)
        {
            var row = pixels.AsSpan(y * stride, size.Width);
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = (byte)random.Next(maximum + 1);
            }
        }

        return pixels;
    }

    /// <summary>Builds an RGBA palette with distinct RGB channels and optional early transparency.</summary>
    /// <param name="count">The number of palette entries.</param>
    /// <param name="transparent">Whether to include transparent samples.</param>
    /// <returns>The RGBA bytes in palette order.</returns>
    private static byte[] MakePalette(int count, bool transparent)
    {
        const int Blue = ImageSize.PixelBytes - sizeof(ushort);
        const int Alpha = ImageSize.PixelBytes - 1;
        var palette = new byte[count * ImageSize.PixelBytes];
        for (var index = 0; index < count; index++)
        {
            var start = index * ImageSize.PixelBytes;
            palette[start] = (byte)index;
            palette[start + 1] = (byte)(byte.MaxValue - index);
            palette[start + Blue] = (byte)(index ^ 0x5A);
            palette[start + Alpha] = transparent && index <= 1 ? (byte)(index << 0x06) : byte.MaxValue;
        }

        return palette;
    }

    /// <summary>A generated palette and raster shape.</summary>
    /// <param name="Size">The pixel dimensions.</param>
    /// <param name="Entries">The palette length.</param>
    /// <param name="Seed">The raster seed.</param>
    private readonly record struct Sample(ImageSize Size, int Entries, int Seed);
}
