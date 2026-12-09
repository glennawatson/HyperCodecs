// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares TIFF-FX writing with the same compression without a TIFF container.</summary>
public class TiffFaxEncoderBenchmarks
{
    /// <summary>The RFC 3949 standard page width.</summary>
    private const int Width = 1_728;

    /// <summary>The horizontal resolution supplied in the fax directory.</summary>
    private const uint HorizontalDotsPerInch = 204;

    /// <summary>The fine vertical resolution supplied in the fax directory.</summary>
    private const uint VerticalDotsPerInch = 196;

    /// <summary>The number of rows in a short fax.</summary>
    private const int ShortPage = 128;

    /// <summary>The number of rows in a full fax.</summary>
    private const int FullPage = 2_200;

    /// <summary>The number of rows before the content moves horizontally.</summary>
    private const int BandHeight = 8;

    /// <summary>The count of staggered horizontal offsets used by the input bands.</summary>
    private const int OffsetCount = 4;

    /// <summary>The reused encoded byte writer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The single page in the test document.</summary>
    private readonly TiffFaxPageSource[] _pages = new TiffFaxPageSource[1];

    /// <summary>Gets or sets the fax profile used for both benchmarks.</summary>
    [Params(TiffFaxProfile.Minimal, TiffFaxProfile.Extended)]
    public TiffFaxProfile Profile { get; set; }

    /// <summary>Gets or sets the number of scanlines in the fax page.</summary>
    [Params(ShortPage, FullPage)]
    public int Height { get; set; }

    /// <summary>Builds the packed page and grows the destination before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int stride = Width / FaxBits.BitsPerByte;
        var pixels = new byte[stride * Height];
        for (var row = 0; row < Height; row++)
        {
            var offset = (row * stride) + ((row / BandHeight) % OffsetCount);
            pixels.AsSpan(offset, stride / OffsetCount).Fill(byte.MaxValue);
        }

        _pages[0] = new(pixels, new(Width, Height), HorizontalDotsPerInch, VerticalDotsPerInch);
        TiffFaxImages.Encode(_pages, Profile, _output, CancellationToken.None);
    }

    /// <summary>Encodes only the compressed fax strip, using the same bit order that the TIFF variant stores.</summary>
    /// <returns>The size of the compressed strip.</returns>
    [Benchmark(Baseline = true)]
    public int EncodeStrip()
    {
        _output.ResetWrittenCount();
        var page = _pages[0];
        if (Profile == TiffFaxProfile.Minimal)
        {
            CcittGroup3Encoder.EncodeTiffFax(page.Pixels.Span, page.Size, _output, CancellationToken.None);
        }
        else
        {
            CcittGroup4Encoder.Encode(page.Pixels.Span, page.Size, _output, CancellationToken.None);
        }

        return _output.WrittenCount;
    }

    /// <summary>Encodes the strip and all TIFF-FX metadata.</summary>
    /// <returns>The size of the complete TIFF-FX document.</returns>
    [Benchmark]
    public int EncodeDocument()
    {
        _output.ResetWrittenCount();
        TiffFaxImages.Encode(_pages, Profile, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
