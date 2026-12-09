// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures expanded JP2 colour output using the same compressed index plane.</summary>
public class HyperCodecsJp2PaletteBenchmarks
{
    /// <summary>The independently encoded index plane reused in all configurations.</summary>
    private const string IndexFixture = "image-jpeg2000.j2k";

    /// <summary>The encoded image reused between invocations.</summary>
    private byte[] _source = [];

    /// <summary>The caller-owned RGBA8 raster.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether a component also supplies a direct output channel.</summary>
    [Params(false, true)]
    public bool Mixed { get; set; }

    /// <summary>Prepares a mapped JP2 and the reusable destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var raw = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", IndexFixture));
        _source = Mixed ? Jp2PaletteInput.BuildMixedRedGreenBlue(raw) : Jp2PaletteInput.BuildRedGreenBlue(raw);
        _pixels = new byte[ImageDecoders.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes and maps the index plane into a packed output.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_source, _pixels, CancellationToken.None);
}
