// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares the accelerated XYZ matrix multiplication with its scalar fallback.</summary>
public class IccRedGreenBlueMatrixBenchmarks
{
    /// <summary>The repeated input red value in linear light.</summary>
    private const double LinearRed = 0.734;

    /// <summary>The repeated input green value in linear light.</summary>
    private const double LinearGreen = 0.213;

    /// <summary>The repeated input blue value in linear light.</summary>
    private const double LinearBlue = 0.409;

    /// <summary>The matrix read from the independent profile.</summary>
    private IccRedGreenBlueMatrix _matrix;

    /// <summary>Constructs a representative matrix outside the timed operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const double RedX = 0.43607;
        const double RedY = 0.22249;
        const double RedZ = 0.01392;
        const double GreenX = 0.38506;
        const double GreenY = 0.71689;
        const double GreenZ = 0.09710;
        const double BlueX = 0.14308;
        const double BlueY = 0.06062;
        const double BlueZ = 0.71391;
        _matrix = new(new(RedX, RedY, RedZ), new(GreenX, GreenY, GreenZ), new(BlueX, BlueY, BlueZ));
    }

    /// <summary>Applies the scalar matrix directly.</summary>
    /// <returns>The converted XYZ value.</returns>
    [Benchmark(Baseline = true)]
    public IccXyz MultiplyScalar() => _matrix.MultiplyScalar(LinearRed, LinearGreen, LinearBlue);

    /// <summary>Applies the best available matrix kernel.</summary>
    /// <returns>The converted XYZ value.</returns>
    [Benchmark]
    public IccXyz Multiply() => _matrix.Multiply(LinearRed, LinearGreen, LinearBlue);
}
