// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Eps;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the EPS writer with an odd edge and multi-line ASCIIHex samples.</summary>
public class EpsEncoderBenchmarks
{
    /// <summary>The edge of a raster with short and full output lines.</summary>
    private const int SmallEdge = 33;

    /// <summary>The edge of a raster large enough to exercise repeated vector conversion.</summary>
    private const int LargeEdge = 521;

    /// <summary>The writer reusing capacity between measurements.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The input raster.</summary>
    private byte[] _pixels = [];

    /// <summary>The selected image dimensions.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width and height of the raster.</summary>
    [Params(SmallEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Creates deterministic RGBA pixels and reserves room for the measured output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < _pixels.Length; index++)
        {
            _pixels[index] = unchecked((byte)index);
        }

        EpsEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
    }

    /// <summary>Writes DSC comments and wrapped RGB hexadecimal into the reused buffer.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeRedGreenBlueAlpha()
    {
        _destination.ResetWrittenCount();
        EpsEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
