// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes 24-bit RGB and 32-bit alpha BMP files into reusable output storage.</summary>
public class HyperCodecsBmpEncodeBenchmarks
{
    /// <summary>An odd width for SIMD blocks followed by a scalar tail.</summary>
    private const int MediumSide = 257;

    /// <summary>A larger image that exercises sustained scanline output.</summary>
    private const int LargeSide = 1_025;

    /// <summary>The caller-owned pixels used in every operation.</summary>
    private byte[] _pixels = [];

    /// <summary>The same RGB samples with every pixel fully opaque.</summary>
    private byte[] _opaquePixels = [];

    /// <summary>The packed dimensions for the selected source.</summary>
    private ImageSize _size;

    /// <summary>The writer reused for each encoding operation.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>Gets or sets both image dimensions in pixels.</summary>
    [Params(1, MediumSide, LargeSide)]
    public int Side { get; set; }

    /// <summary>Generates repeatable pixels and allocates the required output capacity once.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Side, Side);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(0).NextBytes(_pixels);
        _opaquePixels = (byte[])_pixels.Clone();
        for (var alpha = PixelSizes.RgbaBytes - 1; alpha < _opaquePixels.Length; alpha += PixelSizes.RgbaBytes)
        {
            _opaquePixels[alpha] = byte.MaxValue;
        }

        _output = new(_pixels.Length + BmpEncoder.HeaderLength);
    }

    /// <summary>Measures writing one complete BMP to the sized buffer.</summary>
    /// <returns>The length of the encoded file.</returns>
    [Benchmark]
    public int EncodeBmp()
    {
        _output.ResetWrittenCount();
        BmpEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Measures automatic selection and writing of an opaque 24-bit BMP.</summary>
    /// <returns>The length of the encoded file.</returns>
    [Benchmark]
    public int EncodeOpaqueBmp()
    {
        _output.ResetWrittenCount();
        ImageEncoders.Encode(ImageFileFormat.Bmp, _opaquePixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
