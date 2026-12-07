// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes independently encoded RGB and RGBA QOI images into reusable buffers.</summary>
public class QoiImageBenchmarks
{
    /// <summary>The run-heavy RGB gradient.</summary>
    private byte[] _rgb = [];

    /// <summary>The RGBA sample with changing alpha.</summary>
    private byte[] _rgba = [];

    /// <summary>The reusable packed RGBA output.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads the fixtures and allocates enough output for either image.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _rgb = File.ReadAllBytes(Path.Combine(fixtures, "image-qoi-rgb.qoi"));
        _rgba = File.ReadAllBytes(Path.Combine(fixtures, "image-qoi-rgba.qoi"));
        var token = CancellationToken.None;
        var rgb = ImageDecoders.GetSize(_rgb, token);
        var rgba = ImageDecoders.GetSize(_rgba, token);
        _pixels = new byte[Math.Max(rgb.RgbaByteCount, rgba.RgbaByteCount)];
    }

    /// <summary>Decodes the run-heavy RGB gradient.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeRgb()
    {
        _ = ImageDecoders.Decode(_rgb, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the RGBA sample with changing alpha.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeRgba()
    {
        _ = ImageDecoders.Decode(_rgba, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
