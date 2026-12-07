// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Encodes black and white pages with repeated and staggered runs at three sizes.</summary>
public class CcittGroup4EncoderBenchmarks
{
    /// <summary>The width of the small bitmap.</summary>
    private const int SmallEdge = 127;

    /// <summary>The width of the medium bitmap.</summary>
    private const int MediumEdge = 512;

    /// <summary>The width of the large bitmap.</summary>
    private const int LargeEdge = 1_729;

    /// <summary>The number of rows in each repeated band of the source.</summary>
    private const int BandHeight = 8;

    /// <summary>The number of distinct inset positions of the bands.</summary>
    private const int Insets = 4;

    /// <summary>The reusable output writer.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The byte-aligned scan lines for the selected size.</summary>
    private byte[] _pixels = [];

    /// <summary>The selected page dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the square image edge in pixels.</summary>
    [Params(SmallEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Generates the packed rows and grows the output writer outside the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        var options = new CcittFaxOptions(_size, CcittFaxCompression.Group4, false);
        var stride = options.RowBytes;
        _pixels = new byte[options.PackedByteCount];
        for (var row = 0; row < Edge; row++)
        {
            _pixels.AsSpan((row * stride) + ((row / BandHeight) % Insets), stride / Insets).Fill(byte.MaxValue);
        }

        CcittGroup4Encoder.Encode(_pixels, _size, _destination, CancellationToken.None);
    }

    /// <summary>Encodes the selected image into a caller-owned buffer.</summary>
    /// <returns>The number of bytes in the Group 4 block.</returns>
    [Benchmark]
    public int EncodePacked()
    {
        _destination.ResetWrittenCount();
        CcittGroup4Encoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
