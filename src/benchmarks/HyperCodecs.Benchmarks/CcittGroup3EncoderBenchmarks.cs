// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes the same sparse bitmap as a T.4 page and as a reverse-fill TIFF-FX strip.</summary>
public class CcittGroup3EncoderBenchmarks
{
    /// <summary>The small bitmap edge in pixels.</summary>
    private const int SmallEdge = 127;

    /// <summary>The medium bitmap edge in pixels.</summary>
    private const int MediumEdge = 512;

    /// <summary>The large bitmap edge in pixels.</summary>
    private const int LargeEdge = 1_728;

    /// <summary>The fraction of each row to fill and the number of different run positions.</summary>
    private const int Bands = 4;

    /// <summary>The caller-owned buffer retained between invocations.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The generated source pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The size of the generated source.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the square bitmap edge in pixels.</summary>
    [Params(SmallEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Builds a black bar at a different position on successive rows and warms the output writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        var options = new CcittFaxOptions(_size, CcittFaxCompression.Group3OneDimensional, false);
        var stride = options.RowBytes;
        _pixels = new byte[options.PackedByteCount];
        for (var row = 0; row < Edge; row++)
        {
            _pixels.AsSpan((row * stride) + (row % Bands), stride / Bands).Fill(byte.MaxValue);
        }

        CcittFax.EncodeGroup3(_pixels, _size, _destination, CancellationToken.None);
    }

    /// <summary>Encodes a complete T.4 page including its RTC.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeGroup3()
    {
        _destination.ResetWrittenCount();
        CcittFax.EncodeGroup3(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Encodes the same scan lines in TIFF-FX Profile S bit order.</summary>
    /// <returns>The number of bytes committed.</returns>
    [Benchmark]
    public int EncodeTiffFax()
    {
        _destination.ResetWrittenCount();
        CcittGroup3Encoder.EncodeTiffFax(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
