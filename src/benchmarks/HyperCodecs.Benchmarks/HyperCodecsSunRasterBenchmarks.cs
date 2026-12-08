// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes Sun rasterfiles into a reused RGBA buffer.</summary>
public class HyperCodecsSunRasterBenchmarks
{
    /// <summary>The encoded uncompressed BGR rasterfile.</summary>
    private byte[] _blueGreenRed = [];

    /// <summary>The encoded indexed rasterfile with byte encoding.</summary>
    private byte[] _indexed = [];

    /// <summary>The reusable RGBA pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads truecolour and indexed images with identical dimensions.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _blueGreenRed = File.ReadAllBytes(Path.Combine(fixtures, "image-sun-bgr.ras"));
        _indexed = File.ReadAllBytes(Path.Combine(fixtures, "image-sun-indexed-rle.ras"));
        _pixels = new byte[ImageDecoders.GetSize(_blueGreenRed, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes padded BGR rows into packed RGBA pixels.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeBlueGreenRed()
    {
        _ = ImageDecoders.Decode(_blueGreenRed, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Expands byte runs and applies the colour map.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeIndexedRuns()
    {
        _ = ImageDecoders.Decode(_indexed, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
