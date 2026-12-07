// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the rolling vertical synthesis of a full-page JPEG 2000 component.</summary>
public class Jpeg2000WaveletRowBenchmarks
{
    /// <summary>The number of detail levels in the input plane.</summary>
    private const int Levels = 5;

    /// <summary>The absolute page bounds including an odd origin on each axis.</summary>
    private static readonly Jpeg2000Bounds Bounds = new(1, 1, 1817, 2984);

    /// <summary>The reversible packed subbands and row cache.</summary>
    private Buffers<int> _reversible = new([], [], [], [], []);

    /// <summary>The irreversible packed subbands and row cache.</summary>
    private Buffers<float> _irreversible = new([], [], [], [], []);

    /// <summary>Allocates the synthetic subbands and reusable workspaces before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const float Unit = 0.1875F;
        const int Step = 31;
        _reversible = Create<int>();
        _irreversible = Create<float>();
        for (var index = 0; index < _reversible.Packed.Length; index++)
        {
            var value = (sbyte)(index * Step);
            _reversible.Packed[index] = value;
            _irreversible.Packed[index] = value * Unit;
        }
    }

    /// <summary>Delivers the reversible reconstruction in ascending row order.</summary>
    /// <returns>The last reconstructed sample.</returns>
    [Benchmark]
    public int Synthesize53() => Read(_reversible);

    /// <summary>Delivers the irreversible reconstruction in ascending row order.</summary>
    /// <returns>The last reconstructed sample.</returns>
    [Benchmark]
    public float Synthesize97() => Read(_irreversible);

    /// <summary>Allocates the packed input and bounded cache for one transform.</summary>
    /// <typeparam name="T">Integer or floating-point coefficients.</typeparam>
    /// <returns>The reusable benchmark buffers.</returns>
    private static Buffers<T> Create<T>()
        where T : unmanaged
    {
        var size = Bounds.Size;
        var layout = new Jpeg2000WaveletRowsResolution[Levels + 1];
        var capacity = Jpeg2000WaveletRows.Prepare<T>(Bounds, layout);
        return new(new T[size.Width * size.Height], layout, new T[capacity.Samples], new uint[capacity.Tags], new T[capacity.Line]);
    }

    /// <summary>Reads every full-page component row without retaining the completed output.</summary>
    /// <typeparam name="T">The filter's coefficient type.</typeparam>
    /// <param name="buffers">The reusable coefficients and cache.</param>
    /// <returns>A sample from the last row.</returns>
    private static T Read<T>(Buffers<T> buffers)
        where T : unmanaged
    {
        var cache = new Jpeg2000WaveletRowsWorkspace<T>(buffers.Layout, buffers.Samples, buffers.Tags, buffers.Line);
        scoped var source = new Jpeg2000PackedWaveletInput<T>(buffers.Packed, Bounds, Levels);
        var sample = default(T);
        for (var row = Bounds.Top; row < Bounds.Bottom; row++)
        {
            sample = Jpeg2000WaveletRows.Read(cache, ref source, row, CancellationToken.None)[^1];
        }

        return sample;
    }

    /// <summary>The preallocated input and cache for one wavelet family.</summary>
    /// <typeparam name="T">The packed coefficient type.</typeparam>
    /// <param name="Packed">The original coefficients.</param>
    /// <param name="Layout">The resolution layout.</param>
    /// <param name="Samples">The rolling sample and coefficient rows.</param>
    /// <param name="Tags">The row ownership tags.</param>
    /// <param name="Line">Scratch for the horizontal transform.</param>
    private sealed record Buffers<T>(T[] Packed, Jpeg2000WaveletRowsResolution[] Layout, T[] Samples, uint[] Tags, T[] Line)
        where T : unmanaged;
}
