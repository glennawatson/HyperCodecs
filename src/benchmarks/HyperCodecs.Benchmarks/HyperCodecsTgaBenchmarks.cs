// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures raw and packet-encoded TGA decoding with a reused output buffer.</summary>
public class HyperCodecsTgaBenchmarks
{
    /// <summary>The reused output buffer.</summary>
    private byte[] _pixels = [];

    /// <summary>The uncompressed true-colour image.</summary>
    private byte[] _raw = [];

    /// <summary>The same image encoded with run-length packets.</summary>
    private byte[] _rle = [];

    /// <summary>Loads the same raster encoded with and without compression.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _raw = File.ReadAllBytes(Path.Combine(fixtures, "image-tga-color-raw.tga"));
        _rle = File.ReadAllBytes(Path.Combine(fixtures, "image-tga-color-rle.tga"));
        _pixels = new byte[ImageDecoders.GetSize(_raw, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the uncompressed BGR raster.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark(Baseline = true)]
    public byte DecodeRaw()
    {
        _ = ImageDecoders.Decode(_raw, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the run-length BGR raster.</summary>
    /// <returns>The first decoded red sample.</returns>
    [Benchmark]
    public byte DecodeRle()
    {
        _ = ImageDecoders.Decode(_rle, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
