// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures decoding the twelve adaptive pixels of T.88 template zero.</summary>
public class Jbig2ExtendedTemplateBenchmarks
{
    /// <summary>The visible width, deliberately not a multiple of eight.</summary>
    private const int Width = 397;

    /// <summary>The raster height.</summary>
    private const int Height = 173;

    /// <summary>The prepared PDF segments.</summary>
    private byte[] _page = [];

    /// <summary>The reusable packed output.</summary>
    private byte[] _output = [];

    /// <summary>Gets or sets whether one row in three reuses the preceding row.</summary>
    [Params(false, true)]
    public bool Prediction { get; set; }

    /// <summary>Produces a bounded embedded page and allocates the caller's buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var input = Jbig2ExtendedTemplateInput.Build(new(Width, Height), Prediction, false, CancellationToken.None);
        _page = input.Source;
        _output = new byte[input.Expected.Length];
    }

    /// <summary>Reconstructs the page into reusable PDF sample storage.</summary>
    [Benchmark]
    public void Decode() =>
        Jbig2Images.DecodeEmbeddedBilevel(_page.AsSpan(Jbig2ExtendedTemplateInput.FileHeader), [], new ImageSize(Width, Height), _output, CancellationToken.None);
}
