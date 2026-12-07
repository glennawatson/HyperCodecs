// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures lossless writing of PDF pages that share an exact glyph dictionary.</summary>
public class Jbig2SharedBilevelBenchmarks
{
    /// <summary>The width of a small sampled label.</summary>
    private const int LabelWidth = 353;

    /// <summary>The width of a cropped scanned page.</summary>
    private const int ScanWidth = 2_477;

    /// <summary>The number of inputs compressed together.</summary>
    private const int PageCount = 4;

    /// <summary>The byte width of a repeat cell.</summary>
    private const int CellBytes = 3;

    /// <summary>The row height of a repeat cell.</summary>
    private const int CellRows = 24;

    /// <summary>The packed number of pixels per byte.</summary>
    private const int BytePixels = 8;

    /// <summary>The reusable compressed global dictionary.</summary>
    private readonly ArrayBufferWriter<byte> _globals = new();

    /// <summary>The source pages and reusable outputs.</summary>
    private readonly Jbig2BilevelPage[] _pages = new Jbig2BilevelPage[PageCount];

    /// <summary>The three input layouts represented in the benchmark.</summary>
    public enum PageContent
    {
        /// <summary>Repeated black glyphs on a white background.</summary>
        Text = 0,

        /// <summary>White rows with every byte set.</summary>
        White = 1,

        /// <summary>White rows with each last byte masked to the visible width.</summary>
        WhiteWithClearedPadding = 2,
    }

    /// <summary>Gets or sets the page width.</summary>
    [Params(LabelWidth, ScanWidth)]
    public int Width { get; set; }

    /// <summary>Gets or sets the marking and padding of the packed input.</summary>
    [Params(PageContent.Text, PageContent.White, PageContent.WhiteWithClearedPadding)]
    public PageContent Content { get; set; }

    /// <summary>Prepares the packed sources and warms the writer capacities.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var size = new ImageSize(Width, Width);
        var options = new CcittFaxOptions(size, CcittFaxCompression.Group4, false);
        for (var page = 0; page < _pages.Length; page++)
        {
            var pixels = new byte[options.PackedByteCount];
            pixels.AsSpan().Fill(byte.MaxValue);
            switch (Content)
            {
                case PageContent.Text:
                    {
                        Populate(pixels, size, options.RowBytes, page);
                        break;
                    }

                case PageContent.WhiteWithClearedPadding:
                    {
                        var mask = (byte)(byte.MaxValue << (-size.Width & (BytePixels - 1)));
                        for (var rowEnd = options.RowBytes - 1; rowEnd < pixels.Length; rowEnd += options.RowBytes)
                        {
                            pixels[rowEnd] = mask;
                        }

                        break;
                    }

                case PageContent.White:
                    {
                        break;
                    }
            }

            _pages[page] = new(pixels, size, new ArrayBufferWriter<byte>());
        }

        _ = Encode();
    }

    /// <summary>Writes the batch into already grown buffers.</summary>
    /// <returns>The combined byte count of all global and local segments.</returns>
    [Benchmark]
    public int Encode()
    {
        _globals.ResetWrittenCount();
        foreach (ref readonly var page in _pages.AsSpan())
        {
            ((ArrayBufferWriter<byte>)page.Destination).ResetWrittenCount();
        }

        Jbig2Images.EncodeSharedEmbeddedBilevel(_pages, _globals, CancellationToken.None);
        var bytes = _globals.WrittenCount;
        foreach (ref readonly var page in _pages.AsSpan())
        {
            bytes += ((ArrayBufferWriter<byte>)page.Destination).WrittenCount;
        }

        return bytes;
    }

    /// <summary>Draws two repeatable marks in each cell with a page-specific horizontal offset.</summary>
    /// <param name="pixels">The white packed page.</param>
    /// <param name="size">The visible geometry.</param>
    /// <param name="stride">The bytes per row.</param>
    /// <param name="offset">The initial byte on each row.</param>
    private static void Populate(Span<byte> pixels, ImageSize size, int stride, int offset)
    {
        const int GlyphRows = 7;
        const byte Stem = 0x1F;
        const byte Crossbar = 0x03;
        const byte Dot = 0xDF;
        var columns = size.Width / BytePixels;
        for (var y = 0; y <= size.Height - GlyphRows; y += CellRows)
        {
            for (var x = offset; x < columns - 1; x += CellBytes)
            {
                for (var row = 0; row < GlyphRows; row++)
                {
                    pixels[((y + row) * stride) + x] = row % (GlyphRows - 1) == 0 ? Crossbar : Stem;
                }

                pixels[(y * stride) + x + 1] = Dot;
            }
        }
    }
}
