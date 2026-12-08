// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures layer sizing and packed resampling without allocating a result buffer.</summary>
public class Jpeg2000LayerRegistrationBenchmarks
{
    /// <summary>The registered image to render.</summary>
    private byte[] _file = [];

    /// <summary>The reusable scaled RGBA destination.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether the registration and codestream spans separate media boxes.</summary>
    [Params(false, true)]
    public bool Scattered { get; set; }

    /// <summary>Wraps an independent codestream with a fractional layer transform on both axes.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const byte Grid = 4;
        const byte Horizontal = 7;
        const byte Vertical = 3;
        var raw = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"));
        var registration = new Jpeg2000LayerRegistration(Grid, Grid, Horizontal, Vertical, 1, 1);
        _file = JpxReferenceInput.WrapRegistered(raw, registration, Scattered);
        _pixels = new byte[ImageDecoders.GetSize(_file, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Resolves layer geometry without assembling the complete codestream.</summary>
    /// <returns>The registered dimensions.</returns>
    [Benchmark]
    public ImageSize ReadLayerSize() => ImageDecoders.GetSize(_file, CancellationToken.None);

    /// <summary>Decodes and renders the registered layer into caller storage.</summary>
    /// <returns>The registered dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeLayer() => ImageDecoders.Decode(_file, _pixels, CancellationToken.None);
}
