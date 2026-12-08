// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the scanline decoder with a reused floating-point pixel buffer.</summary>
public class HyperCodecsOpenExrBenchmarks
{
    /// <summary>The external encoder's sixteen-line ZIP fixture.</summary>
    private byte[] _source = [];

    /// <summary>The reused packed floating-point RGBA output.</summary>
    private float[] _pixels = [];

    /// <summary>Loads the fixture and sizes the output outside the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-openexr-zip16.exr");
        _source = File.ReadAllBytes(path);
        var size = OpenExrImages.GetSize(_source, CancellationToken.None);
        _pixels = new float[size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes a ZIP scanline image, including its last short chunk.</summary>
    /// <returns>The first HDR sample.</returns>
    [Benchmark]
    public float DecodeZip()
    {
        _ = OpenExrImages.Decode(_source, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
