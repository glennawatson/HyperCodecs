// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks direct decoding to packed bilevel, grayscale, RGB and straight BGRA rows.</summary>
public sealed class PngRasterDecodeTests
{
    /// <summary>Checks sixteen-bit rescaling and channel order across scanline tails and interlace passes.</summary>
    /// <param name="layout">The encoded channels.</param>
    /// <param name="format">The expected output layout.</param>
    /// <param name="channels">The number of source channels.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    [Test]
    [Arguments(Png16BitLayout.Gray, PngRasterFormat.Gray8, 1)]
    [Arguments(Png16BitLayout.GrayAlpha, PngRasterFormat.BlueGreenRedAlpha32, 2)]
    [Arguments(Png16BitLayout.RedGreenBlue, PngRasterFormat.RedGreenBlue24, 3)]
    [Arguments(Png16BitLayout.RedGreenBlueAlpha, PngRasterFormat.BlueGreenRedAlpha32, 4)]
    public void DecodeRaster_GeneratedWideRows_MatchesHighByteOracle(Png16BitLayout layout, PngRasterFormat format, int channels, CancellationToken token)
    {
        const int MaximumWidth = 71;
        const int MaximumHeight = 13;
        const int Iterations = 40;
        Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[1, MaximumHeight],
            Gen.Bool,
            static (width, height, interlaced) => new Shape(new(width, height), interlaced)).Sample(
            shape => MatchesWide(shape, layout, format, channels, token),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Decodes the opaque grayscale depths without expanding them to colour pixels.</summary>
    /// <param name="depth">The PNG sample depth.</param>
    /// <param name="interlaced">Whether the encoder writes Adam7 passes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact packed raster assertion.</returns>
    [Test]
    [Arguments(PngGrayscaleDepth.One, true)]
    [Arguments(PngGrayscaleDepth.Two, true)]
    [Arguments(PngGrayscaleDepth.Four, false)]
    [Arguments(PngGrayscaleDepth.Eight, true)]
    public async Task DecodeRaster_GrayDepths_MatchesPackedGray(PngGrayscaleDepth depth, bool interlaced, CancellationToken token)
    {
        const int Width = 65;
        const int Height = 9;
        var size = new ImageSize(Width, Height);
        var maximum = (1 << (1 << (int)depth)) - 1;
        var input = new byte[Width * Height];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = (byte)((index + (index / Width)) & maximum);
        }

        var expected = GrayOutput(input, size, maximum);
        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(input, size, Width, depth, interlaced, writer, token);
        var format = depth == PngGrayscaleDepth.One ? PngRasterFormat.Bilevel1 : PngRasterFormat.Gray8;
        await Assert.That(MatchesRaster(writer.WrittenMemory, expected, size, format, token)).IsTrue();
    }

    /// <summary>Reads opaque palette entries as RGB and preserves straight colours for partially transparent entries.</summary>
    /// <param name="transparent">Whether the first palette entry has an explicit alpha.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The layout and packed palette output assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeRaster_Indexed_UsesDeclaredOpacity(bool transparent, CancellationToken token)
    {
        const byte PartialAlpha = 0x40;
        const int Height = 2;
        var size = new ImageSize(1, Height);
        var alpha = transparent ? PartialAlpha : byte.MaxValue;
        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeIndexed([1, 0], size, size.Width, [0x12, 0x34, 0x56, alpha, 0xAB, 0xCD, 0xEF, 0xFF], true, writer, token);
        var format = transparent ? PngRasterFormat.BlueGreenRedAlpha32 : PngRasterFormat.RedGreenBlue24;
        ReadOnlySpan<byte> expected = transparent
            ? [0xEF, 0xCD, 0xAB, 0xFF, 0x56, 0x34, 0x12, PartialAlpha]
            : [0xAB, 0xCD, 0xEF, 0x12, 0x34, 0x56];
        await Assert.That(MatchesRaster(writer.WrittenMemory, expected, size, format, token)).IsTrue();
    }

    /// <summary>Writes opaque 8-bit RGB unchanged, and swaps red and blue without premultiplying RGBA.</summary>
    /// <param name="alpha">Whether the image stores an alpha channel.</param>
    /// <param name="interlaced">Whether the encoder writes Adam7 passes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact byte order and stride assertion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DecodeRaster_ByteColor_PreservesStraightSamples(bool alpha, bool interlaced, CancellationToken token)
    {
        const int Width = 37;
        const int Height = 5;
        const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;
        var size = new ImageSize(Width, Height);
        var channels = alpha ? ImageSize.PixelBytes : PackedRedGreenBlueSamples.PixelBytes;
        var input = new byte[Width * Height * channels];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = (byte)index;
        }

        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(input, size, Width * channels, alpha ? PngInputLayout.RedGreenBlueAlpha8 : PngInputLayout.RedGreenBlue24, interlaced, writer, token);
        if (alpha)
        {
            for (var index = 0; index < input.Length; index += channels)
            {
                var red = input[index];
                input[index] = input[index + Blue];
                input[index + Blue] = red;
            }
        }

        var format = alpha ? PngRasterFormat.BlueGreenRedAlpha32 : PngRasterFormat.RedGreenBlue24;
        await Assert.That(MatchesRaster(writer.WrittenMemory, input, size, format, token)).IsTrue();
    }

    /// <summary>Expands consecutive and scattered grayscale bytes without changing their straight opacity.</summary>
    /// <param name="interlaced">Whether the encoder writes Adam7 passes.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact BGRA output assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeRaster_GrayAlpha8_ReplicatesGrayAndPreservesAlpha(bool interlaced, CancellationToken token)
    {
        const int Width = 37;
        const int Height = 9;
        const int Channels = 2;
        const int Blue = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        var size = new ImageSize(Width, Height);
        var input = new byte[Width * Height * Channels];
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < Width * Height; index++)
        {
            var gray = (byte)index;
            var alpha = (byte)~index;
            input[index * Channels] = gray;
            input[(index * Channels) + 1] = alpha;
            var pixel = expected.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            pixel[0] = gray;
            pixel[1] = gray;
            pixel[Blue] = gray;
            pixel[Alpha] = alpha;
        }

        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(input, size, Width * Channels, PngInputLayout.GrayAlpha8, interlaced, writer, token);
        await Assert.That(MatchesRaster(writer.WrittenMemory, expected, size, PngRasterFormat.BlueGreenRedAlpha32, token)).IsTrue();
    }

    /// <summary>Rejects an output buffer that would overwrite the borrowed PNG before inflation completes.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task DecodeRaster_OverlappingDestination_RejectsBeforeWriting(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.Encode([0x12, 0x34, 0x56, 0x78], new(1, 1), ImageSize.PixelBytes, PngInputLayout.RedGreenBlueAlpha8, false, writer, token);
        var encoded = writer.WrittenSpan.ToArray();
        await Assert.That(() => PngDecoder.OpenPacked(encoded, token).DecodeRaster(encoded, token)).Throws<ArgumentException>();
        await Assert.That(encoded.AsSpan().SequenceEqual(writer.WrittenSpan)).IsTrue();
    }

    /// <summary>Converts known grayscale samples independently of the PNG bytes.</summary>
    /// <param name="input">The encoded values before packing.</param>
    /// <param name="size">The source raster dimensions.</param>
    /// <param name="maximum">The highest permitted sample.</param>
    /// <returns>The reference packed output.</returns>
    private static byte[] GrayOutput(ReadOnlySpan<byte> input, ImageSize size, int maximum)
    {
        if (maximum != 1)
        {
            var samples = new byte[input.Length];
            for (var index = 0; index < input.Length; index++)
            {
                samples[index] = (byte)(input[index] * byte.MaxValue / maximum);
            }

            return samples;
        }

        var rowBytes = ImageSize.BilevelRowBytes(size.Width);
        var output = new byte[rowBytes * size.Height];
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                const int LastBit = PngHeader.ByteBits - 1;
                output[(y * rowBytes) + (x / PngHeader.ByteBits)] |= (byte)(input[(y * size.Width) + x] << (LastBit - (x % PngHeader.ByteBits)));
            }
        }

        return output;
    }

    /// <summary>Encodes deterministic original samples and compares each output byte with a separate high-byte conversion.</summary>
    /// <param name="shape">The generated dimensions and scan order.</param>
    /// <param name="layout">The encoded sample order.</param>
    /// <param name="format">The expected output layout.</param>
    /// <param name="channels">The number of source channels.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether every decoded byte matched.</returns>
    private static bool MatchesWide(Shape shape, Png16BitLayout layout, PngRasterFormat format, int channels, CancellationToken token)
    {
        const int Step = 0x1F39;
        const int Start = 0x12FF;
        var size = shape.Size;
        var pixels = size.Width * size.Height;
        var samples = new ushort[pixels * channels];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (ushort)((index * Step) + Start);
        }

        var stride = size.Width * channels;
        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.Encode16(samples, size, stride, layout, shape.Interlaced, writer, token);
        var outputChannels = format == PngRasterFormat.BlueGreenRedAlpha32 ? ImageSize.PixelBytes : channels;
        var expected = new byte[pixels * outputChannels];
        for (var pixel = 0; pixel < pixels; pixel++)
        {
            for (var channel = 0; channel < outputChannels; channel++)
            {
                var sample = samples[(pixel * channels) + OriginalChannel(layout, channel)];
                expected[(pixel * outputChannels) + channel] = (byte)(sample >> PngHeader.ByteBits);
            }
        }

        return MatchesRaster(writer.WrittenMemory, expected, size, format, token);
    }

    /// <summary>Maps a destination byte to the original sample in the independent oracle.</summary>
    /// <param name="layout">The encoded sample order.</param>
    /// <param name="channel">The destination byte offset.</param>
    /// <returns>The sample index for that byte.</returns>
    private static int OriginalChannel(Png16BitLayout layout, int channel) => layout switch
    {
        Png16BitLayout.GrayAlpha => channel == ImageSize.PixelBytes - 1 ? 1 : 0,
        Png16BitLayout.RedGreenBlueAlpha when channel is 0 or PackedRedGreenBlueSamples.PixelBytes - 1 => PackedRedGreenBlueSamples.PixelBytes - 1 - channel,
        _ => channel,
    };

    /// <summary>Checks the packed bytes and leaves a canary after every output row.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <param name="expected">The exact output rows without padding.</param>
    /// <param name="size">The expected image size.</param>
    /// <param name="format">The expected output layout.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the metadata, samples and padding matched.</returns>
    private static bool MatchesRaster(ReadOnlyMemory<byte> source, ReadOnlySpan<byte> expected, ImageSize size, PngRasterFormat format, CancellationToken token)
    {
        const byte Canary = 0xA5;
        var image = PngDecoder.OpenPacked(source, token);
        if (image.Size != size || image.RasterFormat != format || image.RasterByteCount != expected.Length)
        {
            return false;
        }

        var rowBytes = image.RasterRowBytes;
        var stride = rowBytes + 1;
        var output = new byte[stride * size.Height];
        output.AsSpan().Fill(Canary);
        image.DecodeRaster(output, stride, token);
        for (var row = 0; row < size.Height; row++)
        {
            var offset = row * stride;
            if (output[offset + rowBytes] != Canary || !output.AsSpan(offset, rowBytes).SequenceEqual(expected.Slice(row * rowBytes, rowBytes)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated raster extent and its scan order.</summary>
    /// <param name="Size">The image dimensions.</param>
    /// <param name="Interlaced">Whether the encoder uses Adam7.</param>
    private readonly record struct Shape(ImageSize Size, bool Interlaced);
}
