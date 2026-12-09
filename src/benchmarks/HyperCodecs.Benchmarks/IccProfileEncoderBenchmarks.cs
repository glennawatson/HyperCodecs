// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures ICC profile serialization with preallocated caller storage.</summary>
public class IccProfileEncoderBenchmarks
{
    /// <summary>The number of entries in an analytic gamma.</summary>
    private const int GammaEntries = 1;

    /// <summary>The size of a typical sampled curve.</summary>
    private const int SampledEntries = 1_024;

    /// <summary>The size of a curve covering more than one bulk conversion block.</summary>
    private const int LargeEntries = 8_192;

    /// <summary>The unsigned 8.8 representation of gamma 2.0.</summary>
    private const ushort Gamma = 0x0200;

    /// <summary>The media white point of the synthetic D50 device.</summary>
    private static readonly IccXyz White = new(0.9642, 1, 0.8249);

    /// <summary>The red column of the synthetic device's matrix.</summary>
    private static readonly IccXyz Red = new(0.5, 0.25, 0.125);

    /// <summary>The green column of the synthetic device's matrix.</summary>
    private static readonly IccXyz Green = new(0.375, 0.6875, 0.125);

    /// <summary>The blue column of the synthetic device's matrix.</summary>
    private static readonly IccXyz Blue = new(0.0892, 0.0625, 0.5749);

    /// <summary>The reused profile output.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The profile describing the current curve shape.</summary>
    private IccRedGreenBlueDisplayProfile? _profile;

    /// <summary>Gets or sets the number of entries per channel curve.</summary>
    [Params(0, GammaEntries, SampledEntries, LargeEntries)]
    public int CurveEntries { get; set; }

    /// <summary>Creates deterministic curve data and reserves the exact output capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var curve = new ushort[CurveEntries];
        if (curve.Length == GammaEntries)
        {
            curve[0] = Gamma;
        }
        else
        {
            for (var index = 0; index < curve.Length; index++)
            {
                curve[index] = (ushort)((long)index * ushort.MaxValue / (curve.Length - 1));
            }
        }

        _profile = new("Display profile test", "CC0", DateTimeOffset.UnixEpoch, White, new(Red, curve), new(Green, curve), new(Blue, curve));
        _ = _writer.GetSpan(IccProfileEncoder.GetEncodedSize(Required.Value(_profile), CancellationToken.None));
    }

    /// <summary>Serializes one complete red-green-blue matrix profile.</summary>
    /// <returns>The written size including tag padding.</returns>
    [Benchmark]
    public int Encode()
    {
        _writer.ResetWrittenCount();
        IccProfileEncoder.Encode(Required.Value(_profile), _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
