// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares compatible JPEG decoding with JPEG XT detection, alpha and high dynamic range reconstruction.</summary>
public class HyperCodecsJpegXtBenchmarks
{
    /// <summary>The side of the square benchmark fixture.</summary>
    private const ushort Side = 257;

    /// <summary>The number of interleaved output components.</summary>
    private const int SampleCount = Side * Side * ImageSize.PixelBytes;

    /// <summary>The caller-owned RGBA8 destination.</summary>
    private readonly byte[] _pixels = new byte[SampleCount];

    /// <summary>The caller-owned high dynamic range destination.</summary>
    private readonly Half[] _highDynamicRangePixels = new Half[SampleCount];

    /// <summary>The compatible JPEG without extension markers.</summary>
    private byte[] _legacy = [];

    /// <summary>The same compatible JPEG carrying a two-fragment alpha channel.</summary>
    private byte[] _alpha = [];

    /// <summary>The same compatible JPEG carrying Profile D inverse tone mapping.</summary>
    private byte[] _highDynamicRange = [];

    /// <summary>Prepares the encoded comparison inputs outside the timed regions.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _legacy = JpegXtTestImages.GrayJpeg(Side, dark: false, CancellationToken.None);
        _alpha = JpegXtTestImages.Alpha(Side, CancellationToken.None);
        _highDynamicRange = JpegXtTestImages.HighDynamicRange(Side, CancellationToken.None);
    }

    /// <summary>Decodes the compatible JPEG without looking for extensions.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark(Baseline = true)]
    public byte DecodeBase()
    {
        _ = JpegXtImages.DecodeBase(_legacy, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the same compatible JPEG after checking for extensions.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeWithoutExtensions()
    {
        _ = JpegXtImages.Decode(_legacy, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Assembles and decodes the alpha layer in addition to the compatible JPEG.</summary>
    /// <returns>The first reconstructed alpha sample.</returns>
    [Benchmark]
    public byte DecodeAlpha()
    {
        const int Alpha = 3;
        _ = JpegXtImages.Decode(_alpha, _pixels, CancellationToken.None);
        return _pixels[Alpha];
    }

    /// <summary>Decodes the compatible JPEG and applies Profile D inverse tone mapping.</summary>
    /// <returns>The first reconstructed half-float sample.</returns>
    [Benchmark]
    public Half DecodeHighDynamicRange()
    {
        _ = JpegXtImages.DecodeHighDynamicRange(_highDynamicRange, _highDynamicRangePixels, CancellationToken.None);
        return _highDynamicRangePixels[0];
    }
}
