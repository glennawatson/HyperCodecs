// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the brightness pass over a page-sized picture into a reused buffer.</summary>
public class ImageLumaBenchmarks
{
    /// <summary>The seed of the generated pixels.</summary>
    private const int Seed = 21_413;

    /// <summary>The bytes in a BGRA pixel.</summary>
    private const int BytesPerPixel = 4;

    /// <summary>The generated pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The reused brightness bytes.</summary>
    private byte[] _luma = [];

    /// <summary>Gets or sets the number of pixels, from a small crop to a scan of a page.</summary>
    [Params(4_096, 6_000_000)]
    public int Pixels { get; set; }

    /// <summary>Prepares generated pixels and the destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _pixels = new byte[Pixels * BytesPerPixel];
        new SeededRandom(Seed).NextBytes(_pixels);
        _luma = new byte[Pixels];
    }

    /// <summary>Converts every pixel to its brightness.</summary>
    /// <returns>The last brightness, so the work is not removed.</returns>
    [Benchmark]
    public byte FromBgra()
    {
        ImageLuma.FromBgra(_pixels, _luma);
        return _luma[^1];
    }
}
