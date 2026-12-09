// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures decoding of JPEG 2000 components with independent wavelets and precinct grids.</summary>
public class Jpeg2000ComponentCodingBenchmarks
{
    /// <summary>The width and height of the internally generated sample.</summary>
    private const int Side = 129;

    /// <summary>The precinct exponent pair for the component using smaller precincts.</summary>
    private const byte SmallPrecinct = 0x33;

    /// <summary>The second component's alternate decomposition depth.</summary>
    private const int Levels = 3;

    /// <summary>The destination for the independent lossless planes.</summary>
    private readonly int[] _planes = new int[Side * Side * Jpeg2000Header.ColorComponents];

    /// <summary>The destination for the mixed-wavelet RGBA raster.</summary>
    private readonly byte[] _pixels = new byte[Side * Side * ImageSize.PixelBytes];

    /// <summary>The codestream containing only reversible components.</summary>
    private byte[] _reversible = [];

    /// <summary>The codestream containing an irreversible component.</summary>
    private byte[] _mixed = [];

    /// <summary>Generates distinct component resolutions and precincts outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const ushort Layers = 2;
        const float LossyStep = 1F;
        var size = new ImageSize(Side, Side);
        var options = new Jpeg2000SubsampledInputOptions(size, size, 1, Layers, Jpeg2000Progression.ComponentPositionResolutionLayer, false, true);
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> sampling = [new(1, 1), new(1, 1), new(1, 1)];
        _reversible = Jpeg2000SubsampledInput.Build(options, sampling, new(1, Levels, SmallPrecinct, 0), CancellationToken.None);
        _mixed = Jpeg2000SubsampledInput.Build(options, sampling, new(1, Levels, SmallPrecinct, LossyStep), CancellationToken.None);
    }

    /// <summary>Decodes lossless planes with different resolution counts.</summary>
    /// <returns>The native image and plane layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeIndependentPlanes() => Jpeg2000Decoder.DecodePlanar(_reversible, _planes, CancellationToken.None);

    /// <summary>Decodes and packs reversible and irreversible samples into one RGBA image.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeMixedWaveletRaster() => ImageDecoders.Decode(_mixed, _pixels, CancellationToken.None);
}
