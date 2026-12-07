// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the transition between Huffman text and arithmetic symbol bitmaps.</summary>
public class Jbig2HuffmanRefinementBenchmarks
{
    /// <summary>The number of glyphs in a small region.</summary>
    private const int SmallRegion = 6;

    /// <summary>The number of glyphs in a long region.</summary>
    private const int LargeRegion = 513;

    /// <summary>The source segments, dictionary and exact output geometry.</summary>
    private Jbig2HuffmanRefinementFixture _input;

    /// <summary>The output samples reused for the measured calls.</summary>
    private byte[] _output = [];

    /// <summary>Gets or sets the number of refinements in the text region.</summary>
    [Params(SmallRegion, LargeRegion)]
    public int Refinements { get; set; }

    /// <summary>Constructs a valid strip before the benchmark begins.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _input = Jbig2HuffmanRefinementInput.Build(new(Refinements, true, false, 0, 0), CancellationToken.None);
        _output = new byte[_input.Pixels.Length];
    }

    /// <summary>Decodes the mixed Huffman and arithmetic page directly into PDF samples.</summary>
    [Benchmark]
    public void Decode() =>
        Jbig2Images.DecodeEmbeddedBilevel(_input.Page, [], _input.Size, _output, CancellationToken.None);
}
