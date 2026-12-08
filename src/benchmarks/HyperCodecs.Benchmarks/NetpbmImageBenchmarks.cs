// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures decoding Netpbm encodings into a reused RGBA buffer.</summary>
public class NetpbmImageBenchmarks
{
    /// <summary>The common image width, chosen to exercise bitmap row padding.</summary>
    private const int Width = 513;

    /// <summary>The common image height.</summary>
    private const int Height = 257;

    /// <summary>The number of pixels stored in each packed bitmap byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The decoded output size.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The reused output span.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The packed bitmap raster.</summary>
    private byte[] _packed = [];

    /// <summary>The plain colour raster.</summary>
    private byte[] _plain = [];

    /// <summary>The raw RGB8 raster.</summary>
    private byte[] _redGreenBlue = [];

    /// <summary>The raw grayscale raster with 16-bit samples.</summary>
    private byte[] _gray16 = [];

    /// <summary>The raw grayscale raster with 8-bit samples.</summary>
    private byte[] _gray8 = [];

    /// <summary>The raw RGBA8 raster.</summary>
    private byte[] _redGreenBlueAlpha = [];

    /// <summary>Constructs repeatable rasters before BenchmarkDotNet starts timing.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int pixels = Width * Height;
        const int bitmapBytes = ((Width + BitsPerByte - 1) / BitsPerByte) * Height;
        _packed = CreateRaster("P4\n513 257\n"u8, [0x5A], bitmapBytes);
        _plain = CreateRaster("P3\n513 257\n255\n"u8, "32 127 255\n"u8, pixels);
        _redGreenBlue = CreateRaster("P6\n513 257\n255\n"u8, [0x20, 0x7F, 0xFF], pixels);
        _gray16 = CreateRaster("P5\n513 257\n1023\n"u8, [0x01, 0xFD], pixels);
        _gray8 = CreateRaster("P5\n513 257\n255\n"u8, [0x7F], pixels);
        _redGreenBlueAlpha = CreateRaster("P7\nWIDTH 513\nHEIGHT 257\nDEPTH 4\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n"u8, [0x20, 0x7F, 0xFF, 0xC0], pixels);
    }

    /// <summary>Decodes a packed bitmap with padding at each row boundary.</summary>
    /// <returns>The first pixel's brightness.</returns>
    [Benchmark]
    public byte DecodePackedBitmap() => Decode(_packed);

    /// <summary>Decodes RGB samples written as decimal text.</summary>
    /// <returns>The first pixel's red component.</returns>
    [Benchmark]
    public byte DecodePlainRedGreenBlue() => Decode(_plain);

    /// <summary>Decodes RGB samples written as raw bytes.</summary>
    /// <returns>The first pixel's red component.</returns>
    [Benchmark]
    public byte DecodeRawRedGreenBlue() => Decode(_redGreenBlue);

    /// <summary>Decodes and scales raw grayscale samples wider than one byte.</summary>
    /// <returns>The first pixel's brightness.</returns>
    [Benchmark]
    public byte DecodeRawGray16() => Decode(_gray16);

    /// <summary>Decodes raw grayscale bytes into opaque RGBA.</summary>
    /// <returns>The first pixel's brightness.</returns>
    [Benchmark]
    public byte DecodeRawGray8() => Decode(_gray8);

    /// <summary>Decodes raw PAM pixels in the same layout as the output.</summary>
    /// <returns>The first pixel's red component.</returns>
    [Benchmark]
    public byte DecodeRawRedGreenBlueAlpha() => Decode(_redGreenBlueAlpha);

    /// <summary>Repeats a sample pattern after a fixed header.</summary>
    /// <param name="header">The encoded image header.</param>
    /// <param name="sample">The fixed byte pattern representing one or more pixels.</param>
    /// <param name="count">The number of times to repeat the pattern.</param>
    /// <returns>The encoded image.</returns>
    private static byte[] CreateRaster(ReadOnlySpan<byte> header, ReadOnlySpan<byte> sample, int count)
    {
        var source = new byte[header.Length + (sample.Length * count)];
        header.CopyTo(source);
        for (var offset = header.Length; offset < source.Length; offset += sample.Length)
        {
            sample.CopyTo(source.AsSpan(offset));
        }

        return source;
    }

    /// <summary>Runs the public decode entry point and exposes a pixel to BenchmarkDotNet.</summary>
    /// <param name="source">The encoded benchmark image.</param>
    /// <returns>The first output sample.</returns>
    private byte Decode(ReadOnlyMemory<byte> source)
    {
        _ = ImageDecoders.Decode(source, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
