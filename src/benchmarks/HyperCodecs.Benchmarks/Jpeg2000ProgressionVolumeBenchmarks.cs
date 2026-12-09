// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures overlapping JPEG 2000 progression volumes with caller-owned output.</summary>
public class Jpeg2000ProgressionVolumeBenchmarks
{
    /// <summary>The generated image width.</summary>
    private const int Width = 137;

    /// <summary>The generated image height.</summary>
    private const int Height = 93;

    /// <summary>The shared caller-owned destination buffer.</summary>
    private readonly int[] _samples = new int[Width * Height * Jpeg2000Header.ColorComponents];

    /// <summary>The stream carrying its volumes in the main header.</summary>
    private byte[] _main = [];

    /// <summary>The stream carrying one volume per tile-part.</summary>
    private byte[] _local = [];

    /// <summary>Builds both codestreams outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Two = 2;
        const int Three = 3;
        const int TileSide = 67;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(TileSide, TileSide), Two, Three, Jpeg2000Progression.LayerResolutionComponentPosition, true, true);
        Jpeg2000ProgressionVolumesVolume[] volumes =
        [
            new(0, 1, 1, Three, 1, Jpeg2000Progression.ResolutionLayerComponentPosition),
            new(1, Three, 0, Two, Two, Jpeg2000Progression.ComponentPositionResolutionLayer),
            new(0, Three, 0, Three, Three, Jpeg2000Progression.PositionComponentResolutionLayer),
        ];
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(Two, 1), new(1, Two)];
        _main = Jpeg2000SubsampledInput.Build(shape, sampling, null, new(volumes, false), CancellationToken.None);
        _local = Jpeg2000SubsampledInput.Build(shape, sampling, null, new(volumes, true), CancellationToken.None);
    }

    /// <summary>Decodes overlapping volumes declared in the main header.</summary>
    /// <returns>The dimensions and sample count of the native image.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeMainVolumes() => Jpeg2000Decoder.DecodePlanar(_main, _samples, CancellationToken.None);

    /// <summary>Decodes overlapping progression volumes declared across tile-parts.</summary>
    /// <returns>The dimensions and sample count of the native image.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeTileVolumes() => Jpeg2000Decoder.DecodePlanar(_local, _samples, CancellationToken.None);
}
