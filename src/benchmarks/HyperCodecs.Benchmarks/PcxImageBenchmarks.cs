// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes ZSoft PCX into reusable caller-owned output.</summary>
public class PcxImageBenchmarks
{
    /// <summary>The encoded truecolour input and its reusable output.</summary>
    private Raster _redGreenBlue = new([], []);

    /// <summary>The encoded indexed input and its reusable output.</summary>
    private Raster _indexed = new([], []);

    /// <summary>Loads the independently encoded byte-oriented PCX fixtures.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _redGreenBlue = Load("image-pcx-rgb.pcx");
        _indexed = Load("image-pcx-indexed.pcx");
    }

    /// <summary>Expands RLE and interleaves red, green and blue planes.</summary>
    /// <returns>The decoded image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodePcxRedGreenBlue() => ImageDecoders.Decode(_redGreenBlue.Source, _redGreenBlue.Output, CancellationToken.None);

    /// <summary>Expands RLE indices and looks up colours in the trailing VGA palette.</summary>
    /// <returns>The decoded image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodePcxIndexed() => ImageDecoders.Decode(_indexed.Source, _indexed.Output, CancellationToken.None);

    /// <summary>Loads a fixture and prepares its RGBA output buffer.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The input and output buffers.</returns>
    private static Raster Load(string name)
    {
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        var size = ImageDecoders.GetSize(source, CancellationToken.None);
        return new(source, new byte[size.RedGreenBlueAlphaByteCount]);
    }

    /// <summary>The encoded raster and its reusable destination.</summary>
    /// <param name="Source">The encoded PCX.</param>
    /// <param name="Output">The buffer for decoded RGBA pixels.</param>
    private sealed record Raster(byte[] Source, byte[] Output);
}
