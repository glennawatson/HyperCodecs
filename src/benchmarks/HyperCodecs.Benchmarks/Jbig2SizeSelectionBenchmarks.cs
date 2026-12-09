// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures selecting the smallest lossless JBIG2 page streams including any shared dictionary.</summary>
public class Jbig2SizeSelectionBenchmarks
{
    /// <summary>The width of a cropped image.</summary>
    private const int SmallWidth = 353;

    /// <summary>The width of a large sampled page.</summary>
    private const int LargeWidth = 1_477;

    /// <summary>The number of inputs sharing the choice.</summary>
    private const int PageCount = 4;

    /// <summary>The reused global dictionary output.</summary>
    private readonly ArrayBufferWriter<byte> _globals = new();

    /// <summary>The source samples and reused page outputs.</summary>
    private readonly Jbig2BilevelPage[] _pages = new Jbig2BilevelPage[PageCount];

    /// <summary>The input shapes favouring different encodings.</summary>
    public enum PageContent
    {
        /// <summary>Repeated marks on all pages.</summary>
        Marks = 0,

        /// <summary>Flat black pages with cheap independent doubly modified read.</summary>
        Solid = 1,

        /// <summary>Repeated marks on every page except one that is solid.</summary>
        Mixed = 2,

        /// <summary>A batch of textured pages that do not benefit from a common glyph dictionary.</summary>
        Textured = 3,
    }

    /// <summary>Gets or sets the input geometry.</summary>
    [Params(SmallWidth, LargeWidth)]
    public int Width { get; set; }

    /// <summary>Gets or sets the mix of image shapes in the batch.</summary>
    [Params(PageContent.Marks, PageContent.Solid, PageContent.Mixed, PageContent.Textured)]
    public PageContent Content { get; set; }

    /// <summary>Creates the rasters and grows the output buffers before measuring.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var size = new ImageSize(Width, Width);
        var length = new CcittFaxOptions(size, CcittFaxCompression.Group4, false).PackedByteCount;
        for (var index = 0; index < _pages.Length; index++)
        {
            var solid = Content == PageContent.Solid || (Content == PageContent.Mixed && index == 0);
            var pixels = solid ? new byte[length] : Jbig2SizeSelectionInput.RepeatedMarks(size, index);
            if (Content == PageContent.Textured)
            {
                new SeededRandom(index).NextBytes(pixels);
            }

            _pages[index] = new(pixels, size, new ArrayBufferWriter<byte>());
        }

        _ = Encode();
    }

    /// <summary>Encodes a fresh batch, including the selection work.</summary>
    /// <returns>The total number of emitted segment bytes.</returns>
    [Benchmark]
    public int Encode()
    {
        _globals.ResetWrittenCount();
        foreach (ref readonly var page in _pages.AsSpan())
        {
            ((ArrayBufferWriter<byte>)page.Destination).ResetWrittenCount();
        }

        _ = Jbig2Images.EncodeSmallestEmbeddedBilevel(_pages, _globals, CancellationToken.None);
        var length = _globals.WrittenCount;
        foreach (ref readonly var page in _pages.AsSpan())
        {
            length += ((ArrayBufferWriter<byte>)page.Destination).WrittenCount;
        }

        return length;
    }
}
