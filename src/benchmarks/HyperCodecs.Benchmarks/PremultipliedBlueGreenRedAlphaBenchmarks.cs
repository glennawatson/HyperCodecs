// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures scalar and vector conversion of renderer rows with different alpha layouts.</summary>
public class PremultipliedBlueGreenRedAlphaBenchmarks
{
    /// <summary>The input row.</summary>
    private byte[] _source = [];

    /// <summary>The reusable straight-alpha row.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets the row length in pixels.</summary>
    [Params(257, 1920, 3840)]
    public int Width { get; set; }

    /// <summary>Gets or sets a value indicating whether every input pixel is opaque.</summary>
    [Params(true, false)]
    public bool Opaque { get; set; }

    /// <summary>Creates a deterministic row of opaque or partially transparent pixels.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        const int Period = 16;
        const byte HalfAlpha = 128;
        _source = new byte[Width * ImageSize.PixelBytes];
        _destination = new byte[_source.Length];
        _source.AsSpan().Fill(0x40);
        for (var index = 0; index < Width; index++)
        {
            _source[(index * ImageSize.PixelBytes) + Alpha] = !Opaque && index % Period == 0 ? HalfAlpha : byte.MaxValue;
        }
    }

    /// <summary>Converts the input row using scalar arithmetic.</summary>
    /// <returns>The first recovered red byte.</returns>
    [Benchmark(Baseline = true)]
    public byte Scalar()
    {
        PremultipliedBlueGreenRedAlpha.ConvertRow(_source, _destination, vectorize: false);
        return _destination[0];
    }

    /// <summary>Converts the input row using the SIMD opaque-block fast path.</summary>
    /// <returns>The first recovered red byte.</returns>
    [Benchmark]
    public byte Simd()
    {
        PremultipliedBlueGreenRedAlpha.ConvertRow(_source, _destination, vectorize: true);
        return _destination[0];
    }
}
