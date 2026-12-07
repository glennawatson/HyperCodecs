// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Huffman dictionary decoding with shared symbol refinements.</summary>
public class Jbig2HuffmanAggregateBenchmarks
{
    /// <summary>The number of components exercising direct symbol reuse.</summary>
    private const int DirectComponents = 2;

    /// <summary>The number of components in a small mixed symbol.</summary>
    private const int MixedComponents = 12;

    /// <summary>The number of components in a long composite symbol.</summary>
    private const int LargeComposition = 513;

    /// <summary>The number of dependent dictionaries beyond the inline index.</summary>
    private const int LongChain = 12;

    /// <summary>The encoded segments and exact output geometry.</summary>
    private Jbig2HuffmanRefinementFixture _input;

    /// <summary>The output samples reused for the measured calls.</summary>
    private byte[] _output = [];

    /// <summary>The aggregate shapes and table choices used for decoding.</summary>
    public enum DictionaryShape
    {
        /// <summary>Two components borrowed directly from the dictionary.</summary>
        Direct = 0,

        /// <summary>A small aggregate with mixed refinements and borrowed symbols.</summary>
        Mixed = 1,

        /// <summary>A larger aggregate with mixed refinements and borrowed symbols.</summary>
        Large = 2,

        /// <summary>A small aggregate whose instance count uses a custom Huffman table.</summary>
        Custom = 3,

        /// <summary>A small aggregate reached through a chain of re-exporting dictionaries.</summary>
        Chain = 4,
    }

    /// <summary>Gets or sets the layout of the encoded dictionary.</summary>
    [Params(DictionaryShape.Direct, DictionaryShape.Mixed, DictionaryShape.Large, DictionaryShape.Custom, DictionaryShape.Chain)]
    public DictionaryShape Shape { get; set; }

    /// <summary>Constructs a valid page before decoding is timed.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var components = Shape switch
        {
            DictionaryShape.Direct => DirectComponents,
            DictionaryShape.Large => LargeComposition,
            _ => MixedComponents,
        };
        var options = new Jbig2HuffmanAggregateInputOptions(components, true, Shape == DictionaryShape.Custom, 0) { Reexports = Shape == DictionaryShape.Chain ? LongChain : 0 };
        _input = Jbig2HuffmanAggregateInput.Build(options, CancellationToken.None);
        _output = new byte[_input.Pixels.Length];
    }

    /// <summary>Expands the dependent Huffman dictionaries into packed PDF samples.</summary>
    [Benchmark]
    public void Decode() =>
        Jbig2Images.DecodeEmbeddedBilevel(_input.Page, [], _input.Size, _output, CancellationToken.None);
}
