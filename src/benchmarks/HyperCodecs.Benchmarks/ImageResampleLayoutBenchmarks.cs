// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Imaging;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Measures how the block size of the resample's vertical pass changes the cost of weighing twelve 4K rows into one, for every row of a
/// 4K frame. A block as long as the row is the unblocked pass, which writes and rereads the whole sum row for each tap.
/// </summary>
public class ImageResampleLayoutBenchmarks
{
    /// <summary>The pixels in a row.</summary>
    private const int Width = 3840;

    /// <summary>The rows written.</summary>
    private const int Height = 2160;

    /// <summary>The rows weighed into each result row: a Lanczos-3 halving.</summary>
    private const int Taps = 12;

    /// <summary>The channels in a row.</summary>
    private const int RowFloats = Width * 4;

    /// <summary>The ring of weighed rows.</summary>
    private float[] _rows = [];

    /// <summary>Where each weighed row starts.</summary>
    private int[] _offsets = [];

    /// <summary>The weights.</summary>
    private float[] _weights = [];

    /// <summary>The result row.</summary>
    private byte[] _pixels = [];

    /// <summary>The working block.</summary>
    private float[] _block = [];

    /// <summary>Gets or sets the floats in a block; the row length is unblocked.</summary>
    [Params(64, 256, 1024, 4096, RowFloats)]
    public int BlockFloats { get; set; }

    /// <summary>Prepares the rows, weights and block.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 4_421;
        var random = new SeededRandom(Seed);
        _rows = new float[RowFloats * Taps];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = random.Next(byte.MaxValue + 1);
        }

        _offsets = new int[Taps];
        _weights = new float[Taps];
        for (var tap = 0; tap < Taps; tap++)
        {
            _offsets[tap] = tap * RowFloats;
            _weights[tap] = 1F / Taps;
        }

        _pixels = new byte[RowFloats];
        _block = new float[BlockFloats];
    }

    /// <summary>Weighs the rows into every result row of a frame.</summary>
    /// <returns>The first byte, so the work is observed.</returns>
    [Benchmark]
    public byte Down()
    {
        for (var row = 0; row < Height; row++)
        {
            ResampleRows.Down(_rows, _offsets, _weights, _pixels, _block);
        }

        return _pixels[0];
    }
}
