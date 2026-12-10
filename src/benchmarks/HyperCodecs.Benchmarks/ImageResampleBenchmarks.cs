// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures halving a 1080p frame and doubling a 540p frame with each curve, into reused buffers.</summary>
public class ImageResampleBenchmarks
{
    /// <summary>The large frame's size.</summary>
    private static readonly ImageSize Large = new(1920, 1080);

    /// <summary>The small frame's size.</summary>
    private static readonly ImageSize Small = new(960, 540);

    /// <summary>The large frame's pixels.</summary>
    private byte[] _large = [];

    /// <summary>The small frame's pixels.</summary>
    private byte[] _small = [];

    /// <summary>Gets or sets the curve.</summary>
    [Params(ImageResampleKernel.Box, ImageResampleKernel.Triangle, ImageResampleKernel.CatmullRom, ImageResampleKernel.Lanczos3)]
    public ImageResampleKernel Kernel { get; set; }

    /// <summary>Prepares random pixels in both frames.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 9_311;
        _large = new byte[Large.RedGreenBlueAlphaByteCount];
        _small = new byte[Small.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        random.NextBytes(_large);
        random.NextBytes(_small);
    }

    /// <summary>Halves the 1080p frame into the 540p buffer.</summary>
    /// <returns>The first result byte, so the work is observed.</returns>
    [Benchmark]
    public byte Halve()
    {
        ImageResample.Copy(_large, ImageBufferLayout.Packed(Large), _small, ImageBufferLayout.Packed(Small), Kernel, CancellationToken.None);
        return _small[0];
    }

    /// <summary>Doubles the 540p frame into the 1080p buffer.</summary>
    /// <returns>The first result byte, so the work is observed.</returns>
    [Benchmark]
    public byte Double()
    {
        ImageResample.Copy(_small, ImageBufferLayout.Packed(Small), _large, ImageBufferLayout.Packed(Large), Kernel, CancellationToken.None);
        return _large[0];
    }
}
