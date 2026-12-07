// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures writing and reading the packed one-bit images used in PDFs.</summary>
public class Jbig2EmbeddedBilevelBenchmarks
{
    /// <summary>A handheld scan width with partial final bytes.</summary>
    private const int SmallWidth = 267;

    /// <summary>The odd-width cropped scan from an A4-size raster.</summary>
    private const int PageWidth = 2_477;

    /// <summary>The approximate aspect ratio of the workload.</summary>
    private const int HeightNumerator = 3;

    /// <summary>The denominator of the page aspect ratio.</summary>
    private const int HeightDenominator = 2;

    /// <summary>The vertical interval between alternating mark positions.</summary>
    private const int BandRows = 12;

    /// <summary>The width of one stripe, relative to the byte stride.</summary>
    private const int StripeFraction = 4;

    /// <summary>The seed for a textured one-bit image.</summary>
    private const int NoiseSeed = 7421;

    /// <summary>The current reusable encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The packed sample input.</summary>
    private byte[] _pixels = [];

    /// <summary>The packed image with few repeated rows.</summary>
    private byte[] _textured = [];

    /// <summary>The packed destination buffer.</summary>
    private byte[] _destination = [];

    /// <summary>The immutable encoded page used for decoding.</summary>
    private byte[] _page = [];

    /// <summary>The dimensions of the selected raster.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the visible page width.</summary>
    [Params(SmallWidth, PageWidth)]
    public int Width { get; set; }

    /// <summary>Draws alternating black strips on white scan lines and prepares both buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width * HeightNumerator / HeightDenominator);
        var stride = new CcittFaxOptions(_size, CcittFaxCompression.Group4, false).RowBytes;
        var stripe = stride / StripeFraction;
        _pixels = new byte[stride * _size.Height];
        _pixels.AsSpan().Fill(byte.MaxValue);
        for (var row = 0; row < _size.Height; row++)
        {
            _pixels.AsSpan((row * stride) + (((row / BandRows) % StripeFraction) * stripe), stripe).Clear();
        }

        _textured = new byte[_pixels.Length];
        new SeededRandom(NoiseSeed).NextBytes(_textured);
        _destination = new byte[_pixels.Length];
        _ = Encode();
        _page = _encoded.WrittenSpan.ToArray();
    }

    /// <summary>Encodes a single embedded page from its native PDF samples.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int Encode()
    {
        _encoded.ResetWrittenCount();
        Jbig2Images.EncodeEmbeddedBilevel(_pixels, _size, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Encodes a single embedded page with generic arithmetic coding.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeArithmetic()
    {
        _encoded.ResetWrittenCount();
        Jbig2Images.EncodeArithmeticEmbeddedBilevel(_pixels, _size, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Encodes a textured page that cannot skip most rows.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodeArithmeticTextured()
    {
        _encoded.ResetWrittenCount();
        Jbig2Images.EncodeArithmeticEmbeddedBilevel(_textured, _size, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Decodes a single embedded page directly to PDF samples.</summary>
    /// <returns>The number of decoded packed bytes.</returns>
    [Benchmark]
    public int Decode()
    {
        Jbig2Images.DecodeEmbeddedBilevel(_page, [], _size, _destination, CancellationToken.None);
        return _destination.Length;
    }
}
