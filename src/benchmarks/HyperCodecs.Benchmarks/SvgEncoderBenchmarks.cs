// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the cost of wrapping RGBA PNG data in a self-contained SVG image.</summary>
public class SvgEncoderBenchmarks
{
    /// <summary>The width of a small image.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>The unaligned width of the mid-sized sample.</summary>
    private const int PreviewWidth = 257;

    /// <summary>The width of a larger sample crossing several PNG output chunks.</summary>
    private const int FullWidth = 1024;

    /// <summary>The width divided by the height of each sample.</summary>
    private const int AspectRatio = 2;

    /// <summary>The reservation beyond the approximate base64 expansion for PNG and XML framing.</summary>
    private const int FramingAllowance = 4_096;

    /// <summary>The fixed seed for the less compressible input case.</summary>
    private const int Seed = 11_749;

    /// <summary>The output writer shared by invocations of one benchmark case.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The dimensions for the active benchmark case.</summary>
    private ImageSize _size;

    /// <summary>The packed source bytes.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the width of the input raster.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Gets or sets whether the channels are noisy rather than uniform.</summary>
    [Params(false, true)]
    public bool Noise { get; set; }

    /// <summary>Prepares the raster and reserves enough space for either output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        if (Noise)
        {
            new SeededRandom(Seed).NextBytes(_pixels);
        }

        _ = _output.GetSpan(_pixels.Length + (_pixels.Length / AspectRatio) + FramingAllowance);
    }

    /// <summary>Encodes the PNG payload without the SVG wrapper.</summary>
    /// <returns>The encoded PNG byte count.</returns>
    [Benchmark(Baseline = true)]
    public int EncodePng()
    {
        _output.ResetWrittenCount();
        PngEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes a complete SVG with its PNG data URL.</summary>
    /// <returns>The encoded SVG byte count.</returns>
    [Benchmark]
    public int EncodeSvg()
    {
        _output.ResetWrittenCount();
        SvgEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
