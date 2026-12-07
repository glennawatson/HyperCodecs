// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures opt-in approximate symbol matching, compression, and fidelity checking.</summary>
public class Jbig2ApproximateBenchmarks
{
    /// <summary>The number of images sharing the dictionary.</summary>
    private const int PageCount = 3;

    /// <summary>The number of glyph cells across a small page.</summary>
    private const int SmallPage = 13;

    /// <summary>The number of glyph cells across a larger page.</summary>
    private const int LargePage = 35;

    /// <summary>The number of distinct bit masks in the large candidate set.</summary>
    private const int ManyGlyphs = 1 << 8;

    /// <summary>The allowed number of changed pixels in an input glyph.</summary>
    private const int PixelLimit = 2;

    /// <summary>The reused dictionary sink.</summary>
    private readonly ArrayBufferWriter<byte> _globals = new();

    /// <summary>The source rasters and reused page sinks.</summary>
    private readonly Jbig2BilevelPage[] _pages = new Jbig2BilevelPage[PageCount];

    /// <summary>Gets or sets the number of cells across the page.</summary>
    [Params(SmallPage, LargePage)]
    public int Cells { get; set; }

    /// <summary>Gets or sets whether to exercise a large set of equal-size, similar originals.</summary>
    [Params(false, true)]
    public bool Diverse { get; set; }

    /// <summary>Constructs the synthetic input and grows the writers before timing.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var width = Cells * Jbig2ApproximateInput.Cell;
        var size = new ImageSize(width, width);
        Span<byte> patterns = stackalloc byte[ManyGlyphs];
        for (var index = 0; index < patterns.Length; index++)
        {
            patterns[index] = (byte)index;
        }

        for (var index = 0; index < _pages.Length; index++)
        {
            var variants = Diverse && index != 0 ? patterns : [0, (byte)(1 << index)];
            var pixels = Jbig2ApproximateInput.Make(size, variants, CancellationToken.None);
            _pages[index] = new(pixels, size, new ArrayBufferWriter<byte>());
        }

        _ = Encode();
        _ = EncodeRefined();
        _ = EncodeDictionaryRefined();
    }

    /// <summary>Encodes a complete batch into already grown writers.</summary>
    /// <returns>The selected dictionary use and whether any original samples changed.</returns>
    [Benchmark]
    public Jbig2BilevelEncoding Encode()
    {
        ResetOutputs();
        return Jbig2Images.EncodeApproximateEmbeddedBilevel(_pages, _globals, PixelLimit, CancellationToken.None);
    }

    /// <summary>Encodes a batch with exact reconstruction of substituted glyphs.</summary>
    /// <returns>The selected independent or shared lossless coding.</returns>
    [Benchmark]
    public Jbig2BilevelEncoding EncodeRefined()
    {
        ResetOutputs();
        return Jbig2Images.EncodeRefinedEmbeddedBilevel(_pages, _globals, PixelLimit, CancellationToken.None);
    }

    /// <summary>Encodes a batch with each exact substitution in the shared refinement dictionary.</summary>
    /// <returns>The selected independent or shared lossless coding.</returns>
    [Benchmark]
    public Jbig2BilevelEncoding EncodeDictionaryRefined()
    {
        ResetOutputs();
        return Jbig2Images.EncodeDictionaryRefinedEmbeddedBilevel(_pages, _globals, PixelLimit, CancellationToken.None);
    }

    /// <summary>Reuses the space already reserved by the dictionary and page sinks.</summary>
    private void ResetOutputs()
    {
        _globals.ResetWrittenCount();
        foreach (ref readonly var page in _pages.AsSpan())
        {
            ((ArrayBufferWriter<byte>)page.Destination).ResetWrittenCount();
        }
    }
}
