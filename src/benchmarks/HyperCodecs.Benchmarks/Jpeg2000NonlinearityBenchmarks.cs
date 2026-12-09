// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native and packed Annex K decoding with caller-owned buffers.</summary>
public class Jpeg2000NonlinearityBenchmarks
{
    /// <summary>Reusable native component descriptors.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[1];

    /// <summary>The independent grayscale codestream with a nonlinear marker.</summary>
    private byte[] _encoded = [];

    /// <summary>The reusable native sample destination.</summary>
    private int[] _samples = [];

    /// <summary>The reusable RGBA destination.</summary>
    private byte[] _redGreenBlueAlpha = [];

    /// <summary>Gets or sets whether to decode a lookup table instead of a gamma curve.</summary>
    [Params(false, true)]
    public bool Lookup { get; set; }

    /// <summary>Wraps a published test codestream in the selected Annex K transform.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"));
        _encoded = Jpeg2000NonlinearInput.WithMain(source, Lookup ? Jpeg2000NonlinearInput.Invert : Jpeg2000NonlinearInput.SquareRoot);
        var layout = Jpeg2000Decoder.GetPlanarInformation(_encoded, _planes, CancellationToken.None);
        _samples = new int[layout.SampleCount];
        _redGreenBlueAlpha = new byte[layout.Size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Reads the transformed precision without decoding the coefficients.</summary>
    /// <returns>The decoded native range.</returns>
    [Benchmark]
    public Jpeg2000SamplePrecision ReadPrecision()
    {
        _ = Jpeg2000Decoder.GetPlanarInformation(_encoded, _planes, CancellationToken.None);
        return _planes[0].Precision;
    }

    /// <summary>Reconstructs and transforms the native sample plane.</summary>
    /// <returns>The native layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodePlane() => Jpeg2000Decoder.DecodePlanar(_encoded, _samples, CancellationToken.None);

    /// <summary>Reconstructs the transformed samples and packs them into RGBA.</summary>
    /// <returns>The output dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRaster() => ImageDecoders.Decode(_encoded, _redGreenBlueAlpha, CancellationToken.None);
}
