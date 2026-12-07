// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares scalar and vector implementations of forward Paeth prediction.</summary>
public class HyperCodecsPngEncodeFilterBenchmarks
{
    /// <summary>The row width, selected to include a scalar tail.</summary>
    private const int Width = 1921;

    /// <summary>The row being filtered.</summary>
    private readonly byte[] _row = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The original row above the one being filtered.</summary>
    private readonly byte[] _above = new byte[Width * ImageSize.PixelBytes];

    /// <summary>The filtered bytes.</summary>
    private readonly byte[] _filtered = new byte[Width * ImageSize.PixelBytes];

    /// <summary>Fills the two input rows with reproducible sample differences.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 12_751;
        var random = new SeededRandom(Seed);
        random.NextBytes(_row);
        random.NextBytes(_above);
    }

    /// <summary>Filters the row using scalar byte predictors.</summary>
    /// <returns>The last filtered sample.</returns>
    [Benchmark(Baseline = true)]
    public byte FilterScalar()
    {
        PngWriteFilters.Filter(_row, _above, 0, _filtered, ImageSize.PixelBytes, vectorize: false);
        return _filtered[^1];
    }

    /// <summary>Filters the row using vector predictors followed by a scalar tail.</summary>
    /// <returns>The last filtered sample.</returns>
    [Benchmark]
    public byte FilterSimd()
    {
        PngWriteFilters.Filter(_row, _above, 0, _filtered, ImageSize.PixelBytes, vectorize: true);
        return _filtered[^1];
    }
}
