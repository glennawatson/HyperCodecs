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
    private const int RedGreenBlueChannels = 3;

    /// <summary>The encoded RGB row.</summary>
    private readonly byte[] _redGreenBlue = new byte[Width * RedGreenBlueChannels];

    /// <summary>The RGBA output or the preceding reconstructed RGBA row.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Width * ImageSize.PixelBytes];

    /// <summary>Fills the input data with a repeatable pattern.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var x = 0; x < _redGreenBlue.Length; x++)
        {
            _redGreenBlue[x] = (byte)x;
            _redGreenBlueAlpha[x] = (byte)~x;
        }
    }

    /// <summary>Applies the scalar PNG Up filter.</summary>
    /// <returns>The first reconstructed byte.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Up")]
    public byte UpScalar()
    {
        PngFilters.Up(_redGreenBlue, _redGreenBlueAlpha.AsSpan(0, _redGreenBlue.Length), vectorize: false);
        return _redGreenBlue[0];
    }

    /// <summary>Applies the SIMD PNG Up filter.</summary>
    /// <returns>The first reconstructed byte.</returns>
    [Benchmark]
    [BenchmarkCategory("Up")]
    public byte UpSimd()
    {
        PngFilters.Up(_redGreenBlue, _redGreenBlueAlpha.AsSpan(0, _redGreenBlue.Length), vectorize: true);
        return _redGreenBlue[0];
    }

    /// <summary>Expands an RGB row with scalar pixel arithmetic.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Rgb")]
    public byte RedGreenBlueScalar()
    {
        PngPixelFormat.ExpandRedGreenBlue(_redGreenBlue, _redGreenBlueAlpha, vectorize: false);
        return _redGreenBlueAlpha[0];
    }

    /// <summary>Expands an RGB row with a SIMD shuffle.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark]
    [BenchmarkCategory("Rgb")]
    public byte RedGreenBlueSimd()
    {
        PngPixelFormat.ExpandRedGreenBlue(_redGreenBlue, _redGreenBlueAlpha, vectorize: true);
        return _redGreenBlueAlpha[0];
    }

    /// <summary>Expands a grayscale row using scalar pixel arithmetic.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Gray")]
    public byte GrayScalar()
    {
        PngPixelFormat.ExpandGray(_redGreenBlue.AsSpan(0, Width), _redGreenBlueAlpha, vectorize: false);
        return _redGreenBlueAlpha[0];
    }

    /// <summary>Expands a grayscale row using a SIMD shuffle.</summary>
    /// <returns>The first output byte.</returns>
    [Benchmark]
    [BenchmarkCategory("Gray")]
    public byte GraySimd()
    {
        PngPixelFormat.ExpandGray(_redGreenBlue.AsSpan(0, Width), _redGreenBlueAlpha, vectorize: true);
        return _redGreenBlueAlpha[0];
    }
}
