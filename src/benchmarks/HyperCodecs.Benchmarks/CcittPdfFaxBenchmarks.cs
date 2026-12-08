// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures PDF fax encoding and decoding for the three coding schemes.</summary>
public class CcittPdfFaxBenchmarks
{
    /// <summary>The scan width, including an incomplete final byte.</summary>
    private const int Width = 1_729;

    /// <summary>The number of scan lines.</summary>
    private const int Height = 513;

    /// <summary>The PDF image width when the fax columns include an extra margin.</summary>
    private const int VisibleWidth = 1_641;

    /// <summary>The height of one group of rows sharing the same pattern.</summary>
    private const int BandRows = 11;

    /// <summary>The number of horizontal positions of the black bar.</summary>
    private const int Bands = 5;

    /// <summary>The reusable coded bytes.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The synthetic sample input.</summary>
    private byte[] _pixels = [];

    /// <summary>The copy of the encoded PDF stream used for reconstruction.</summary>
    private byte[] _stream = [];

    /// <summary>The encoded rows without the declared end marker.</summary>
    private byte[] _compatibleStream = [];

    /// <summary>The reusable packed decode buffer.</summary>
    private byte[] _destination = [];

    /// <summary>The selected PDF coding and framing flags.</summary>
    private CcittPdfFaxOptions _options;

    /// <summary>Gets or sets the PDF coding scheme.</summary>
    [Params(-1, 0, 2)]
    public int EncodingScheme { get; set; }

    /// <summary>Gets or sets whether the encoded lines are aligned.</summary>
    [Params(false, true)]
    public bool Aligned { get; set; }

    /// <summary>Builds a staggered bilevel page and warms both output buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _options = new(new(Width, Height), EncodingScheme, EncodingScheme >= 0, Aligned, true, false);
        var stride = _options.Layout.RowBytes;
        var band = stride / Bands;
        _pixels = new byte[_options.PackedByteCount];
        _pixels.AsSpan().Fill(byte.MaxValue);
        for (var y = 0; y < Height; y++)
        {
            _pixels.AsSpan((y * stride) + (((y / BandRows) % Bands) * band), band).Clear();
        }

        _destination = new byte[_pixels.Length];
        _ = Encode();
        _stream = _encoded.WrittenSpan.ToArray();
        _encoded.ResetWrittenCount();
        CcittFax.EncodePdf(_pixels, _options with { EndOfBlock = false }, _encoded, CancellationToken.None);
        _compatibleStream = _encoded.WrittenSpan.ToArray();
    }

    /// <summary>Writes packed PDF samples into the reusable output.</summary>
    /// <returns>The encoded size.</returns>
    [Benchmark]
    public int Encode()
    {
        _encoded.ResetWrittenCount();
        CcittFax.EncodePdf(_pixels, _options, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Decodes into the reusable packed raster.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public int Decode() => CcittFax.DecodePdf(_stream, _destination, _options, CancellationToken.None);

    /// <summary>Decodes a stream missing its declared end marker into the reusable raster.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public int DecodeCompatible() => CcittFax.DecodePdf(_compatibleStream, _destination, _options, CcittPdfFaxReadMode.Compatible, CancellationToken.None);

    /// <summary>Decodes the fax rows while clipping to narrower PDF image dimensions.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public int DecodeRaster() => CcittFax.DecodePdfRaster(_stream, _destination, _options, new(VisibleWidth, Height), CancellationToken.None);
}
