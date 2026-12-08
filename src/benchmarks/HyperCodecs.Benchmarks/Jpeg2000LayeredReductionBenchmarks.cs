// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures resolution selection when packet headers carry quality-layer state.</summary>
public class Jpeg2000LayeredReductionBenchmarks
{
    /// <summary>The number of quality layers in the lossless stream.</summary>
    private const ushort Layers = 3;

    /// <summary>The number of wavelet decompositions in the test image.</summary>
    private const int Levels = 3;

    /// <summary>The layered JP2 sample.</summary>
    private byte[] _encoded = [];

    /// <summary>The reused native component planes.</summary>
    private int[] _destination = [];

    /// <summary>Gets or sets the number of finest resolutions to omit.</summary>
    [Params(0, Levels)]
    public int Reduction { get; set; }

    /// <summary>Generates the test stream and allocates its output planes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _encoded = Jpeg2000NativeSamplesBenchmarks.CreateSample(lossy: false, Layers);
        Span<Jpeg2000SamplePrecision> precisions = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumComponents];
        var information = Jpeg2000Decoder.GetComponentInformation(_encoded, precisions, Reduction, CancellationToken.None);
        _destination = new int[information.SampleCount];
    }

    /// <summary>Decodes the retained coefficients with all their quality layers.</summary>
    /// <returns>The reduced component layout.</returns>
    [Benchmark]
    public Jpeg2000ComponentInformation Decode() => Jpeg2000Decoder.DecodeComponents(_encoded, _destination, Reduction, CancellationToken.None);
}
