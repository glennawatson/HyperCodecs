// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares scalar and vector implementations of PNG row operations.</summary>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class HyperCodecsPngKernelsBenchmarks
{
    /// <summary>The width of the RGB row in pixels, including a scalar tail.</summary>
    private const int Width = 1_921;

    /// <summary>The number of channels in one RGB pixel.</summary>
    private const int RgbChannels = 3;

    /// <summary>The encoded RGB row.</summary>
    private readonly byte[] _rgb = new byte[Width * RgbChannels];

    /// <summary>The RGBA output or the preceding reconstructed RGBA row.</summary>
    private readonly byte[] _rgba = new byte[Width * ImageSize.PixelBytes];

    /// <summary>Fills the input data with a repeatable pattern.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var x = 0; x < _rgb.Length; x++)
        {
            _rgb[x] = (byte)x;
            _rgba[x] = (byte)~x;
        }
    }

    /// <summary>Applies the scalar PNG Up filter.</summary>
    /// <returns>The first reconstructed byte.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Up")]
    public byte UpScalar()
    {
        PngFilters.Up(_rgb, _rgba.AsSpan(0, _rgb.Length), vectorize: false);
        return _rgb[0];
    }

    /// <summary>Applies the SIMD PNG Up filter.</summary>
    /// <returns>The first reconstructed byte.</returns>
    [Benchmark]
    [BenchmarkCategory("Up")]
    public byte UpSimd()
    {
        PngFilters.Up(_rgb, _rgba.AsSpan(0, _rgb.Length), vectorize: true);
        return _rgb[0];
    }

    /// <summary>Expands an RGB row with scalar pixel arithmetic.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Rgb")]
    public byte RgbScalar()
    {
        PngPixelFormat.ExpandRgb(_rgb, _rgba, vectorize: false);
        return _rgba[0];
    }

    /// <summary>Expands an RGB row with a SIMD shuffle.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark]
    [BenchmarkCategory("Rgb")]
    public byte RgbSimd()
    {
        PngPixelFormat.ExpandRgb(_rgb, _rgba, vectorize: true);
        return _rgba[0];
    }

    /// <summary>Expands a grayscale row using scalar pixel arithmetic.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Gray")]
    public byte GrayScalar()
    {
        PngPixelFormat.ExpandGray(_rgb.AsSpan(0, Width), _rgba, vectorize: false);
        return _rgba[0];
    }

    /// <summary>Expands a grayscale row using a SIMD shuffle.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark]
    [BenchmarkCategory("Gray")]
    public byte GraySimd()
    {
        PngPixelFormat.ExpandGray(_rgb.AsSpan(0, Width), _rgba, vectorize: true);
        return _rgba[0];
    }
}
