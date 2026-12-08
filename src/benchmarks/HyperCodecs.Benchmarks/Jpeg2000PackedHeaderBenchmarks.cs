// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures indexing and decoding packet headers packed across interleaved tile-parts.</summary>
public class Jpeg2000PackedHeaderBenchmarks
{
    /// <summary>The caller-owned native sample buffer.</summary>
    private readonly int[] _samples = new int[Jpeg2000PackedHeaderInput.Size.Width * Jpeg2000PackedHeaderInput.Size.Height];

    /// <summary>The stream with packet headers in PPM.</summary>
    private byte[] _main = [];

    /// <summary>The stream with packet headers announced by PPT before its bodies.</summary>
    private byte[] _tile = [];

    /// <summary>Generates two interleaved tiles with packed headers and delimiters.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _main = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.Main, true, CancellationToken.None).Data;
        _tile = Jpeg2000PackedHeaderInput.Build(Jpeg2000PackedHeaderInput.Placement.EarlierTile, true, CancellationToken.None).Data;
    }

    /// <summary>Decodes headers carried in numbered PPM segments.</summary>
    /// <returns>The native planar image layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeMainPacking() => Jpeg2000Decoder.DecodePlanar(_main, _samples, CancellationToken.None);

    /// <summary>Decodes headers carried in PPT segments that also cover later tile-parts.</summary>
    /// <returns>The native planar image layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeTilePacking() => Jpeg2000Decoder.DecodePlanar(_tile, _samples, CancellationToken.None);
}
