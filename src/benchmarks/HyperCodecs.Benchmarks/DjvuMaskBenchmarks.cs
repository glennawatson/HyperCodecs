// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Djvu;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares equivalent scalar and SIMD compositing over a wide row with mixed masks.</summary>
public class DjvuMaskBenchmarks
{
    /// <summary>The width in pixels, including one final partial mask byte.</summary>
    private const int Width = 4097;

    /// <summary>The RGBA foreground words.</summary>
    private readonly uint[] _foreground = new uint[Width];

    /// <summary>The packed mask for the row.</summary>
    private readonly byte[] _mask = new byte[DjvuCcittGroupFour.GetStride(Width)];

    /// <summary>The reused RGBA destination words.</summary>
    private readonly uint[] _destination = new uint[Width];

    /// <summary>Builds a row with every mask byte value represented.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var index = 0; index < _mask.Length; index++)
        {
            _mask[index] = (byte)index;
        }

        _foreground.AsSpan().Fill(uint.MaxValue);
    }

    /// <summary>Applies each bit to one pixel using the portable scalar fallback.</summary>
    /// <returns>A selected foreground word from the updated row.</returns>
    [Benchmark(Baseline = true)]
    public uint CompositeScalar()
    {
        DjvuMaskPixels.CompositeScalar(_destination, _foreground, _mask);
        return _destination[^DjvuCcittGroupFour.PixelsPerByte];
    }

    /// <summary>Applies each complete mask byte using the hardware-supported kernel when available.</summary>
    /// <returns>A selected foreground word from the updated row.</returns>
    [Benchmark]
    public uint CompositeVector()
    {
        DjvuMaskPixels.CompositeRow(_destination, _foreground, _mask);
        return _destination[^DjvuCcittGroupFour.PixelsPerByte];
    }
}
