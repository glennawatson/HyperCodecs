// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures predictive JPEG writing on generated RGB8 and full-depth grayscale rasters.</summary>
public class HyperCodecsJpegLosslessEncoderBenchmarks
{
    /// <summary>A complete-vector small input.</summary>
    private const int Small = 64;

    /// <summary>An odd side that exercises vector tails.</summary>
    private const int Odd = 259;

    /// <summary>A larger input for sustained predictor and entropy work.</summary>
    private const int Large = 1024;

    /// <summary>The first color pattern's step along the columns.</summary>
    private const int ColorStep = 13;

    /// <summary>The step of the unsigned 16-bit sample pattern.</summary>
    private const int SampleStep = 97;

    /// <summary>The byte offset of blue in RGBA.</summary>
    private const int Blue = 2;

    /// <summary>The reused encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The generated packed RGBA raster.</summary>
    private byte[] _pixels = [];

    /// <summary>The generated unsigned 16-bit grayscale raster.</summary>
    private ushort[] _samples = [];

    /// <summary>Gets or sets the width and height of the generated rasters.</summary>
    [Params(Small, Odd, Large)]
    public int Side { get; set; }

    /// <summary>Generates deterministic ramps and local detail without a stored image fixture.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var width = Side;
        _pixels = new byte[new ImageSize(width, width).RedGreenBlueAlphaByteCount];
        _samples = new ushort[width * width];
        for (var y = 0; y < width; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = (y * width) + x;
                var pixel = index * ImageSize.PixelBytes;
                _pixels[pixel] = unchecked((byte)(x * ColorStep));
                _pixels[pixel + 1] = unchecked((byte)(y * ColorStep));
                _pixels[pixel + Blue] = unchecked((byte)(x ^ y));
                _pixels[pixel + ImageSize.PixelBytes - 1] = byte.MaxValue;
                _samples[index] = unchecked((ushort)((x * SampleStep) + (y ^ x)));
            }
        }
    }

    /// <summary>Encodes the lossless RGB frame and returns its compressed size.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeJpegLosslessRedGreenBlue()
    {
        _output.ResetWrittenCount();
        JpegLosslessEncoder.Encode(_pixels, new(Side, Side), _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes the lossless full-depth grayscale frame and returns its compressed size.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeJpegLosslessGray16()
    {
        _output.ResetWrittenCount();
        JpegLosslessEncoder.EncodeRaw(_samples, new(new(Side, Side), JpegLosslessEncoding.MaximumPrecision, 1), _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
