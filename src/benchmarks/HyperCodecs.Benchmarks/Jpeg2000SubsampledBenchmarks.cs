// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native 4:2:0 decoding with precincts and clipped tiles at full and reduced resolution.</summary>
public class Jpeg2000SubsampledBenchmarks
{
    /// <summary>The number of dyadic decompositions to signal.</summary>
    private const int Levels = 3;

    /// <summary>The number of extra quality layers tested with positional packet order.</summary>
    private const ushort Layered = 3;

    /// <summary>The encoded image with a single layer in LRCP order.</summary>
    private byte[] _linear = [];

    /// <summary>The same planes with position-first packets and three quality layers.</summary>
    private byte[] _positioned = [];

    /// <summary>The reused output planes.</summary>
    private int[] _samples = [];

    /// <summary>The reused output descriptors.</summary>
    private Jpeg2000ComponentPlane[] _planes = [];

    /// <summary>Gets or sets the number of finest resolutions to omit.</summary>
    [Params(0, Levels)]
    public int Reduction { get; set; }

    /// <summary>Generates the stream and reserves the caller-owned output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Width = 519;
        const int Height = 399;
        const int TileSide = 128;
        const byte Half = 2;
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> spacing = [new(1, 1), new(Half, Half), new(Half, Half)];
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileSide, TileSide), Levels, 1, Jpeg2000Progression.LayerResolutionComponentPosition, true, true);
        _linear = Jpeg2000SubsampledInput.Build(shape, spacing, CancellationToken.None);
        _positioned = Jpeg2000SubsampledInput.Build(shape with { Layers = Layered, Order = Jpeg2000Progression.PositionComponentResolutionLayer }, spacing, CancellationToken.None);
        _planes = new Jpeg2000ComponentPlane[Jpeg2000Decoder.MaximumComponents];
        _samples = new int[Jpeg2000Decoder.GetPlanarInformation(_linear, _planes, Reduction, CancellationToken.None).SampleCount];
    }

    /// <summary>Reads SIZ and computes the distinct output plane layouts.</summary>
    /// <returns>The reference-grid dimensions and sample count.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation ReadLayout() => Jpeg2000Decoder.GetPlanarInformation(_linear, _planes, Reduction, CancellationToken.None);

    /// <summary>Decodes single-layer packets in resolution and component order.</summary>
    /// <returns>The reconstructed component layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeLinear() => Jpeg2000Decoder.DecodePlanar(_linear, _samples, Reduction, CancellationToken.None);

    /// <summary>Decodes three quality layers in position-first order.</summary>
    /// <returns>The reconstructed component layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodePositioned() => Jpeg2000Decoder.DecodePlanar(_positioned, _samples, Reduction, CancellationToken.None);
}
