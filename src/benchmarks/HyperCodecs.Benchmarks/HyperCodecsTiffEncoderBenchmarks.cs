// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures TIFF strip encoding and Zstandard reconstruction on packed RGBA8 data.</summary>
public class HyperCodecsTiffEncoderBenchmarks
{
    /// <summary>The small icon edge length in pixels.</summary>
    private const int IconEdge = 32;

    /// <summary>The medium image edge length in pixels.</summary>
    private const int ImageEdge = 512;

    /// <summary>The large image edge length in pixels.</summary>
    private const int LargeImageEdge = 2_048;

    /// <summary>The reusable encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The sample pixels at the selected size.</summary>
    private byte[] _pixels = [];

    /// <summary>The selected input dimensions.</summary>
    private ImageSize _size;

    /// <summary>The Zstandard page decoded in the read benchmark.</summary>
    private byte[] _zstandard = [];

    /// <summary>The reusable decoded raster.</summary>
    private byte[] _decoded = [];

    /// <summary>Gets or sets the square image edge in pixels.</summary>
    [Params(IconEdge, ImageEdge, LargeImageEdge)]
    public int Edge { get; set; }

    /// <summary>Creates the input and grows the output writer outside the measurement window.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        FillPixels(_pixels, _size);
        TiffEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        _ = EncodeBigTiffZstandard();
        _ = EncodeLumaChromaZstandard();
        _ = EncodeZstandard();
        _zstandard = _destination.WrittenSpan.ToArray();
        _decoded = new byte[_pixels.Length];
        _ = DecodeZstandard();
    }

    /// <summary>Encodes an uncompressed page into the reused writer.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark(Baseline = true)]
    public int EncodeRedGreenBlueAlpha8() => Encode(TiffEncodingCompression.Uncompressed);

    /// <summary>Encodes a PackBits page with independent rows.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodePackBits() => Encode(TiffEncodingCompression.PackBits);

    /// <summary>Encodes a single page using horizontally predicted LZW.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeLzw() => Encode(TiffEncodingCompression.Lzw);

    /// <summary>Encodes a page using horizontally predicted zlib members.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeDeflate() => Encode(TiffEncodingCompression.Deflate);

    /// <summary>Encodes a page as independent Zstandard strip frames.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeZstandard()
    {
        _destination.ResetWrittenCount();
        TiffImages.Encode(_pixels, _size, _destination, TiffEncodingCompression.Zstandard, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes RGBA pixels as aligned Zstandard strips in BigTIFF.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeBigTiffZstandard()
    {
        _destination.ResetWrittenCount();
        BigTiffEncoder.EncodeZstandard(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Converts RGBA pixels to centered YCbCr and encodes independent Zstandard strips.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeLumaChromaZstandard()
    {
        _destination.ResetWrittenCount();
        TiffImages.EncodeLumaChroma(_pixels, _size, _destination, TiffChromaSubsampling.HalfBoth, TiffEncodingCompression.Zstandard, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Inflates the Zstandard strips and converts them into the reused raster.</summary>
    /// <returns>The decoded image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeZstandard() => TiffImages.Decode(_zstandard, 0, _decoded, CancellationToken.None);

    /// <summary>Builds alternating constant and gradient rows to exercise repeat and literal paths.</summary>
    /// <param name="pixels">The packed source raster.</param>
    /// <param name="size">The image dimensions.</param>
    private static void FillPixels(Span<byte> pixels, ImageSize size)
    {
        const byte FlatSample = 0x7F;
        const int Blue = 2;
        var stride = size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < size.Height; y++)
        {
            var row = pixels.Slice(y * stride, stride);
            if ((y & 1) == 0)
            {
                row.Fill(FlatSample);
                continue;
            }

            for (var x = 0; x < size.Width; x++)
            {
                var pixel = row.Slice(x * ImageSize.PixelBytes, ImageSize.PixelBytes);
                pixel[0] = (byte)x;
                pixel[1] = (byte)y;
                pixel[Blue] = (byte)(x ^ y);
                pixel[^1] = byte.MaxValue;
            }
        }
    }

    /// <summary>Writes one page into the reused sink.</summary>
    /// <param name="compression">The strip compression.</param>
    /// <returns>The number of encoded bytes.</returns>
    private int Encode(TiffEncodingCompression compression)
    {
        _destination.ResetWrittenCount();
        TiffEncoder.Encode(_pixels, _size, _destination, compression, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
