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
    private const int RedGreenBlue = 3;

    /// <summary>The number of palette entries, forcing eight-bit indices with a bounded range.</summary>
    private const int PaletteEntries = 129;

    /// <summary>The dimensions shared by the benchmark inputs.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The caller-owned packed destination reused by all methods.</summary>
    private readonly byte[] _destination = new byte[Width * Height * RedGreenBlue * sizeof(ushort)];

    /// <summary>The generated bilevel image.</summary>
    private ReadOnlyMemory<byte> _bilevel;

    /// <summary>The generated indexed image.</summary>
    private ReadOnlyMemory<byte> _indexed;

    /// <summary>The generated sixteen-bit RGB image.</summary>
    private ReadOnlyMemory<byte> _redGreenBlue16;

    /// <summary>The generated eight-bit RGBA image.</summary>
    private ReadOnlyMemory<byte> _redGreenBlueAlpha8;

    /// <summary>Gets or sets whether the test inputs use Adam7.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Creates deterministic source images outside the measured methods.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Pattern = 23;
        var pixels = new byte[Width * Height];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)((index / Pattern) & 1);
        }

        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(pixels, Size, Width, PngGrayscaleDepth.One, Interlaced, writer, CancellationToken.None);
        _bilevel = writer.WrittenSpan.ToArray();
        writer.Clear();

        var palette = new byte[PaletteEntries * ImageSize.PixelBytes];
        for (var index = 0; index < PaletteEntries; index++)
        {
            var color = palette.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            color[..RedGreenBlue].Fill((byte)index);
            color[^1] = byte.MaxValue;
        }

        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)((index / Pattern) % PaletteEntries);
        }

        PngEncoder.EncodeIndexed(pixels, Size, Width, palette, Interlaced, writer, CancellationToken.None);
        _indexed = writer.WrittenSpan.ToArray();
        writer.Clear();

        var words = new ushort[pixels.Length * RedGreenBlue];
        for (var index = 0; index < words.Length; index++)
        {
            words[index] = unchecked((ushort)(index * Pattern));
        }

        PngEncoder.Encode16(words, Size, Width * RedGreenBlue, Png16BitLayout.RedGreenBlue, Interlaced, writer, CancellationToken.None);
        _redGreenBlue16 = writer.WrittenSpan.ToArray();
        writer.Clear();

        var redGreenBlueAlpha = new byte[Size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < redGreenBlueAlpha.Length; index++)
        {
            redGreenBlueAlpha[index] = (byte)(index * Pattern);
        }

        PngEncoder.Encode(redGreenBlueAlpha, Size, Interlaced, writer, CancellationToken.None);
        _redGreenBlueAlpha8 = writer.WrittenMemory;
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
    public byte DecodeRedGreenBlue16() => Decode(_redGreenBlue16);

    /// <summary>Expands opaque palette entries directly into RGB24.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeRasterIndexed() => DecodeRaster(_indexed.Span);

    /// <summary>Writes straight BGRA bytes without staging an RGBA image.</summary>
    /// <returns>The first byte of the last row.</returns>
    [Benchmark]
    public byte DecodeRasterBlueGreenRedAlpha8() => DecodeRaster(_redGreenBlueAlpha8.Span);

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
