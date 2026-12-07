// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Reads original PNG samples without expanding them to RGBA.</summary>
public class PngNativeDecodeBenchmarks
{
    /// <summary>An odd width exercises partial output bytes and vector tails.</summary>
    private const int Width = 769;

    /// <summary>The number of rows in each image.</summary>
    private const int Height = 129;

    /// <summary>The RGB sample count.</summary>
    private const int Rgb = 3;

    /// <summary>The number of palette entries, forcing eight-bit indices with a bounded range.</summary>
    private const int PaletteEntries = 129;

    /// <summary>The dimensions shared by the benchmark inputs.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The caller-owned packed destination reused by all methods.</summary>
    private readonly byte[] _destination = new byte[Width * Height * Rgb * sizeof(ushort)];

    /// <summary>The generated bilevel image.</summary>
    private ReadOnlyMemory<byte> _bilevel;

    /// <summary>The generated indexed image.</summary>
    private ReadOnlyMemory<byte> _indexed;

    /// <summary>The generated sixteen-bit RGB image.</summary>
    private ReadOnlyMemory<byte> _rgb16;

    /// <summary>The generated eight-bit RGBA image.</summary>
    private ReadOnlyMemory<byte> _rgba8;

    /// <summary>Gets or sets whether the test inputs use Adam7.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Creates deterministic source images outside the measured methods.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Pattern = 23;
        var pixels = new byte[Width * Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)((i / Pattern) & 1);
        }

        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(pixels, Size, Width, PngGrayscaleDepth.One, Interlaced, writer, CancellationToken.None);
        _bilevel = writer.WrittenSpan.ToArray();
        writer.Clear();

        var palette = new byte[PaletteEntries * ImageSize.PixelBytes];
        for (var i = 0; i < PaletteEntries; i++)
        {
            var color = palette.AsSpan(i * ImageSize.PixelBytes, ImageSize.PixelBytes);
            color[..Rgb].Fill((byte)i);
            color[^1] = byte.MaxValue;
        }

        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)((i / Pattern) % PaletteEntries);
        }

        PngEncoder.EncodeIndexed(pixels, Size, Width, palette, Interlaced, writer, CancellationToken.None);
        _indexed = writer.WrittenSpan.ToArray();
        writer.Clear();

        var words = new ushort[pixels.Length * Rgb];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = unchecked((ushort)(i * Pattern));
        }

        PngEncoder.Encode16(words, Size, Width * Rgb, Png16BitLayout.Rgb, Interlaced, writer, CancellationToken.None);
        _rgb16 = writer.WrittenSpan.ToArray();
        writer.Clear();

        var rgba = new byte[Size.RgbaByteCount];
        for (var index = 0; index < rgba.Length; index++)
        {
            rgba[index] = (byte)(index * Pattern);
        }

        PngEncoder.Encode(rgba, Size, Interlaced, writer, CancellationToken.None);
        _rgba8 = writer.WrittenMemory;
    }

    /// <summary>Restores packed one-bit grayscale rows.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeBilevel() => Decode(_bilevel);

    /// <summary>Restores validated eight-bit palette indices without looking up colours.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeIndexed() => Decode(_indexed);

    /// <summary>Restores RGB channels in big-endian word order.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeRgb16() => Decode(_rgb16);

    /// <summary>Expands opaque palette entries directly into RGB24.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeRasterIndexed() => DecodeRaster(_indexed.Span);

    /// <summary>Writes straight BGRA bytes without staging an RGBA image.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeRasterBgra8() => DecodeRaster(_rgba8.Span);

    /// <summary>Opens the file and reconstructs the packed raster in the reused buffer.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <returns>The first byte of the last row.</returns>
    private byte Decode(ReadOnlyMemory<byte> source)
    {
        var image = PngDecoder.OpenPacked(source, CancellationToken.None);
        image.Decode(_destination, CancellationToken.None);
        return _destination[(int)image.RowBytes * (Height - 1)];
    }

    /// <summary>Writes the decoded raster into the reused output buffer.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <returns>The first byte of the last row.</returns>
    private byte DecodeRaster(ReadOnlySpan<byte> source)
    {
        var image = PngDecoder.OpenPackedSpan(source, CancellationToken.None);
        image.DecodeRaster(_destination, CancellationToken.None);
        return _destination[image.RasterByteCount - image.RasterRowBytes];
    }
}
