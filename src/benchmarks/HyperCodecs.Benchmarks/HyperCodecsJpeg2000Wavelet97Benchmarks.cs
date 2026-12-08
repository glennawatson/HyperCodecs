// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures inverse 9/7 lifting of one packed component plane.</summary>
public class HyperCodecsJpeg2000Wavelet97Benchmarks
{
    /// <summary>The small plane size using stack scratch storage.</summary>
    private const int Small = 64;

    /// <summary>The larger plane size using pooled scratch storage.</summary>
    private const int Large = 512;

    /// <summary>The original packed subbands, reused between operations.</summary>
    private float[] _coefficients = [];

    /// <summary>The caller-owned working copy.</summary>
    private float[] _plane = [];

    /// <summary>Gets or sets the width and height of the component plane.</summary>
    [Params(Small, Large)]
    public int Edge { get; set; }

    /// <summary>Prepares identical coefficients for each inverse transform.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 31_620;
        const int MinimumValue = -64;
        const int MaximumValue = 64;
        var random = new SeededRandom(Seed);
        var area = Edge * Edge;
        _coefficients = new float[area];
        _plane = new float[area];
        for (var index = 0; index < area; index++)
        {
            _coefficients[index] = random.Next(MinimumValue, MaximumValue);
        }
    }

    /// <summary>Copies and reconstructs one component from three packed resolutions.</summary>
    /// <returns>The last reconstructed sample.</returns>
    [Benchmark]
    public float Reconstruct97()
    {
        const int Levels = 3;
        _coefficients.AsSpan().CopyTo(_plane);
        Jpeg2000Wavelet97.Reconstruct(_plane, new(0, 0, (uint)Edge, (uint)Edge), Levels, CancellationToken.None);
        return _plane[^1];
    }
}
