// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the TIFF decoder with damaged and truncated files in every supported coding.</summary>
public sealed class TiffFuzzTests
{
    /// <summary>The width of the seed images.</summary>
    private const int Width = 20;

    /// <summary>The height of the seed images.</summary>
    private const int Height = 20;

    /// <summary>The tile dimension of the tiled JPEG seeds.</summary>
    private const int Tile = 16;

    /// <summary>The number of generated files for each seed.</summary>
    private const int Cases = 150;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The JPEG quality of the JPEG seeds.</summary>
    private const int Quality = 80;

    /// <summary>The multiplier that spreads sample values over the byte range.</summary>
    private const int Spread = 29;

    /// <summary>The offset between the colour channels.</summary>
    private const int ChannelOffset = 70;

    /// <summary>The byte offset of green in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The byte offset of blue in a pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The byte offset of alpha in a pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The largest number of pages decoded from one damaged file.</summary>
    private const int PageLimit = 2;

    /// <summary>Checks that damaged files are decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_DamagedFiles_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Of(seed).Sample(source => Decodes(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Checks that enormous declared dimensions are rejected without a huge allocation or decode loop.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_HugeDeclaredFields_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.HugeFields(seed).Sample(
                source => MutatedStreams.Accepts(() => TiffImages.Decode(source, 0, new byte[MutatedStreams.SmallBuffer], cancellationToken)),
                seed: Seed,
                iter: Cases,
                threads: 1);
        }
    }

    /// <summary>Checks that every prefix of a file is decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_Prefixes_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Prefixes(seed).Sample(source => Decodes(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Encodes the seed image with every coding the product writer supports.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The valid seed files.</returns>
    private static List<byte[]> Seeds(CancellationToken cancellationToken)
    {
        var pixels = Pixels();
        var gray = new byte[Width * Height];
        for (var index = 0; index < gray.Length; index++)
        {
            gray[index] = pixels[index * ImageSize.PixelBytes];
        }

        var size = new ImageSize(Width, Height);
        var seeds = new List<byte[]>();
        foreach (var compression in new[]
        {
            TiffEncodingCompression.Default,
            TiffEncodingCompression.Uncompressed,
            TiffEncodingCompression.Lzw,
            TiffEncodingCompression.Deflate,
            TiffEncodingCompression.PackBits,
            TiffEncodingCompression.Zstandard,
        })
        {
            var writer = new ArrayBufferWriter<byte>();
            TiffImages.Encode(pixels, size, writer, compression, cancellationToken);
            seeds.Add(writer.WrittenSpan.ToArray());
        }

        AddLumaChroma(seeds, pixels, size, cancellationToken);
        AddJpeg(seeds, pixels, gray, size, cancellationToken);
        return seeds;
    }

    /// <summary>Adds luma-chroma files in each subsampling.</summary>
    /// <param name="seeds">The seed list.</param>
    /// <param name="pixels">The RGBA pixels.</param>
    /// <param name="size">The image size.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void AddLumaChroma(List<byte[]> seeds, byte[] pixels, ImageSize size, CancellationToken cancellationToken)
    {
        foreach (var subsampling in Enum.GetValues<TiffChromaSubsampling>())
        {
            var writer = new ArrayBufferWriter<byte>();
            TiffImages.EncodeLumaChroma(pixels, size, writer, subsampling, TiffEncodingCompression.Uncompressed, cancellationToken);
            seeds.Add(writer.WrittenSpan.ToArray());
        }
    }

    /// <summary>Adds baseline JPEG strip and tile files.</summary>
    /// <param name="seeds">The seed list.</param>
    /// <param name="pixels">The RGBA pixels.</param>
    /// <param name="gray">The gray pixels.</param>
    /// <param name="size">The image size.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void AddJpeg(List<byte[]> seeds, byte[] pixels, byte[] gray, ImageSize size, CancellationToken cancellationToken)
    {
        var tile = new ImageSize(Tile, Tile);
        var color = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpeg(pixels, size, color, Quality, JpegChromaSubsampling.Yuv420, cancellationToken);
        seeds.Add(color.WrittenSpan.ToArray());
        var grayWriter = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpegGray(gray, size, grayWriter, Quality, cancellationToken);
        seeds.Add(grayWriter.WrittenSpan.ToArray());
        var colorTiles = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpegTiles(pixels, size, tile, colorTiles, Quality, JpegChromaSubsampling.Yuv420, cancellationToken);
        seeds.Add(colorTiles.WrittenSpan.ToArray());
        var grayTiles = new ArrayBufferWriter<byte>();
        TiffImages.EncodeJpegGrayTiles(gray, size, tile, grayTiles, Quality, cancellationToken);
        seeds.Add(grayTiles.WrittenSpan.ToArray());
    }

    /// <summary>Builds a colour gradient image.</summary>
    /// <returns>The opaque RGBA8 pixels.</returns>
    private static byte[] Pixels()
    {
        var pixels = new byte[Width * Height * ImageSize.PixelBytes];
        for (var index = 0; index < Width * Height; index++)
        {
            var value = ((index % Width * Spread) + (index / Width * Spread)) % (byte.MaxValue + 1);
            var offset = index * ImageSize.PixelBytes;
            pixels[offset] = (byte)value;
            pixels[offset + GreenOffset] = (byte)((value + ChannelOffset) % (byte.MaxValue + 1));
            pixels[offset + BlueOffset] = (byte)(byte.MaxValue - value);
            pixels[offset + AlphaOffset] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Decodes a damaged file.</summary>
    /// <param name="source">The damaged file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the outcome was acceptable.</returns>
    private static bool Decodes(byte[] source, CancellationToken cancellationToken) => MutatedStreams.Accepts(() =>
    {
        var pages = TiffImages.GetPageCount(source, cancellationToken);
        for (var page = 0; page < Math.Min(pages, PageLimit); page++)
        {
            var size = TiffImages.GetSize(source, page, cancellationToken);
            if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
            {
                continue;
            }

            _ = TiffImages.Decode(source, page, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
        }
    });
}
