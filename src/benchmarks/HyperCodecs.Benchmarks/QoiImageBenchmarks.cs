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
    private byte[] _redGreenBlue = [];

    /// <summary>The RGBA sample with changing alpha.</summary>
    private byte[] _redGreenBlueAlpha = [];

    /// <summary>The reusable packed RGBA output.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads the fixtures and allocates enough output for either image.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _redGreenBlue = File.ReadAllBytes(Path.Combine(fixtures, "image-qoi-rgb.qoi"));
        _redGreenBlueAlpha = File.ReadAllBytes(Path.Combine(fixtures, "image-qoi-rgba.qoi"));
        var token = CancellationToken.None;
        var redGreenBlue = ImageDecoders.GetSize(_redGreenBlue, token);
        var redGreenBlueAlpha = ImageDecoders.GetSize(_redGreenBlueAlpha, token);
        _pixels = new byte[Math.Max(redGreenBlue.RedGreenBlueAlphaByteCount, redGreenBlueAlpha.RedGreenBlueAlphaByteCount)];
    }

    /// <summary>Decodes the run-heavy RGB gradient.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeRedGreenBlue()
    {
        _ = ImageDecoders.Decode(_redGreenBlue, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the RGBA sample with changing alpha.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeRedGreenBlueAlpha()
    {
        _ = ImageDecoders.Decode(_redGreenBlueAlpha, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
