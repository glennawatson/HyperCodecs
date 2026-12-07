// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures decoding PDF pages backed by retained JBIG2 dictionary contexts.</summary>
public class Jbig2DictionaryContextBenchmarks
{
    /// <summary>The number of symbols that establish the initial contexts.</summary>
    private const int Training = 8;

    /// <summary>The fixture page, global dictionaries and known output geometry.</summary>
    private Jbig2DictionaryContextFixture _input;

    /// <summary>The packed samples supplied by the caller.</summary>
    private byte[] _pixels = [];

    /// <summary>The bitmap coding modes and the sizes of their context tables.</summary>
    public enum Shape
    {
        /// <summary>Compact refinements with Huffman framing.</summary>
        HuffmanRefinement = 0,

        /// <summary>Direct bitmaps with the ten-pixel generic template.</summary>
        CompactGeneric = 1,

        /// <summary>Direct bitmaps with the sixteen-pixel generic template.</summary>
        FullGeneric = 2,

        /// <summary>Full refinements and a composite symbol in an arithmetic dictionary stream.</summary>
        ArithmeticRefinement = 3,
    }

    /// <summary>Gets or sets the dictionary mode under measurement.</summary>
    [Params(Shape.HuffmanRefinement, Shape.CompactGeneric, Shape.FullGeneric, Shape.ArithmeticRefinement)]
    public Shape Mode { get; set; }

    /// <summary>Builds a PDF-style page plus its separate global context source.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var coding = Mode switch
        {
            Shape.HuffmanRefinement => Jbig2DictionaryContextInput.Coding.Huffman,
            Shape.ArithmeticRefinement => Jbig2DictionaryContextInput.Coding.Refinement,
            _ => Jbig2DictionaryContextInput.Coding.Generic,
        };
        var options = new Jbig2DictionaryContextInputOptions(coding, Training, 0)
        {
            Compact = Mode == Shape.HuffmanRefinement,
            Custom = Mode == Shape.HuffmanRefinement,
            Path = Jbig2DictionaryContextInput.References.Chain,
            Global = true,
            WideGeneric = Mode == Shape.FullGeneric,
            Composite = Mode == Shape.ArithmeticRefinement,
        };
        _input = Jbig2DictionaryContextInput.Build(options, CancellationToken.None);
        _pixels = new byte[_input.Pixels.Length];
    }

    /// <summary>Decodes the retained-context page into caller-owned one-bit samples.</summary>
    [Benchmark]
    public void Decode() => Jbig2Images.DecodeEmbeddedBilevel(_input.Page, _input.Globals, _input.Size, _pixels, CancellationToken.None);
}
