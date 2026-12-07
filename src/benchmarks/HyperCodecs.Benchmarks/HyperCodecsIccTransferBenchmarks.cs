// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures quantizing linear ICC output by table lookup versus the transfer equation.</summary>
public class HyperCodecsIccTransferBenchmarks
{
    /// <summary>The number of linear samples in one benchmark invocation.</summary>
    private const int Samples = 4096;

    /// <summary>The linear to nonlinear transition.</summary>
    private const double Cutoff = 0.0031308;

    /// <summary>The slope of the linear region.</summary>
    private const double Slope = 12.92;

    /// <summary>The scaling factor of the nonlinear curve.</summary>
    private const double Scale = 1.055;

    /// <summary>The offset of the nonlinear curve.</summary>
    private const double Offset = 0.055;

    /// <summary>The inverse of the sRGB gamma denominator.</summary>
    private const double InverseGamma = 1.0 / 2.4;

    /// <summary>The reused input channels.</summary>
    private readonly double[] _linear = new double[Samples];

    /// <summary>The reused destination codes.</summary>
    private readonly byte[] _encoded = new byte[Samples];

    /// <summary>Prepares nonordered samples including some outside the sRGB gamut.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Step = 2861;
        const double Range = 1.2;
        const double Lower = 0.1;
        for (var i = 0; i < _linear.Length; i++)
        {
            _linear[i] = (((i * Step) & (Samples - 1)) * (Range / Samples)) - Lower;
        }
    }

    /// <summary>Uses the direct IEC transfer equation as a baseline.</summary>
    /// <returns>The reused destination.</returns>
    [Benchmark(Baseline = true)]
    public byte[] Analytic()
    {
        for (var i = 0; i < _linear.Length; i++)
        {
            var value = Math.Clamp(_linear[i], 0, 1);
            var encoded = value <= Cutoff ? Slope * value : (Scale * Math.Pow(value, InverseGamma)) - Offset;
            _encoded[i] = (byte)Math.Round(encoded * byte.MaxValue);
        }

        return _encoded;
    }

    /// <summary>Uses precomputed code boundaries to avoid a power per channel.</summary>
    /// <returns>The reused destination.</returns>
    [Benchmark]
    public byte[] Lookup()
    {
        for (var i = 0; i < _linear.Length; i++)
        {
            _encoded[i] = IccSrgbTransfer.Encode(_linear[i]);
        }

        return _encoded;
    }
}
