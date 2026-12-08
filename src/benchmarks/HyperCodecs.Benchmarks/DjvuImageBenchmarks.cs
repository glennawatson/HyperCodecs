// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures DjVu page inspection and Group 4 raster decoding separately.</summary>
public class DjvuImageBenchmarks
{
    /// <summary>The encoded single-page Group 4 document.</summary>
    private byte[] _source = [];

    /// <summary>The reused RGBA output buffer.</summary>
    private byte[] _destination = [];

    /// <summary>Loads the independently encoded Group 4 payload and sizes the output once.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-group4.djvu"));
        var size = DjvuImages.GetSize(_source, 0, CancellationToken.None);
        _destination = new byte[size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Reads the stored dimensions without decompressing the mask.</summary>
    /// <returns>The stored page dimensions.</returns>
    [Benchmark]
    public ImageSize ReadPageSize() => DjvuImages.GetSize(_source, 0, CancellationToken.None);

    /// <summary>Writes the bitonal page to the reused RGBA buffer.</summary>
    /// <returns>The dimensions of the decoded page.</returns>
    [Benchmark]
    public ImageSize DecodeGroup4() => DjvuImages.Decode(_source, 0, _destination, CancellationToken.None);
}
