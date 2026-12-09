// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Sgi;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packed-to-planar SGI writing with reused output capacity.</summary>
public class SgiEncoderBenchmarks
{
    /// <summary>The edge of the scalar-only raster.</summary>
    private const int ScalarEdge = 3;

    /// <summary>The edge of a medium raster with a scalar tail.</summary>
    private const int MediumEdge = 257;

    /// <summary>The edge of a large raster with a scalar tail.</summary>
    private const int LargeEdge = 1_025;

    /// <summary>The seed for the RGBA samples.</summary>
    private const int Seed = 0x534749;

    /// <summary>The reused encoded output.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The packed RGBA input.</summary>
    private byte[] _pixels = [];

    /// <summary>The current dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the side length in pixels.</summary>
    [Params(ScalarEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Allocates the input and output once per case.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(_pixels);
        _output = new(_pixels.Length + SgiHeader.Length);
    }

    /// <summary>Writes bottom-up RGBA planes and the required SGI header.</summary>
    /// <returns>The byte length of the encoded file.</returns>
    [Benchmark]
    public int EncodeVerbatimRedGreenBlueAlpha()
    {
        _output.ResetWrittenCount();
        SgiEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
