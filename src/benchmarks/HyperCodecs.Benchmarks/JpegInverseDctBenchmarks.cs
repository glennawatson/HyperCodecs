// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures inverse reconstruction for constant, sparse and dense JPEG blocks.</summary>
public class JpegInverseDctBenchmarks
{
    /// <summary>The input quantised coefficients in natural order.</summary>
    private readonly int[] _coefficients = new int[JpegDctOrder.Coefficients];

    /// <summary>The quantisation table used by the block.</summary>
    private readonly ushort[] _steps = new ushort[JpegDctOrder.Coefficients];

    /// <summary>The block's reusable sample storage.</summary>
    private readonly byte[] _samples = new byte[JpegDctOrder.Coefficients];

    /// <summary>Gets or sets the original JPEG sample precision.</summary>
    [Params(8, 12)]
    public int Precision { get; set; }

    /// <summary>Gets or sets the number of nonzero AC values in the block.</summary>
    [Params(0, 6, JpegDctOrder.Coefficients - 1)]
    public int AcValues { get; set; }

    /// <summary>Populates a representative signed coefficient block outside the timed path.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int DcValue = 19;
        const int Step = 5;
        const int Period = 17;
        Array.Clear(_coefficients);
        _coefficients[0] = DcValue;
        for (var index = 1; index <= AcValues; index++)
        {
            var magnitude = (index % Period) + 1;
            _coefficients[index] = (index & 1) == 0 ? magnitude : -magnitude;
        }

        Array.Fill(_steps, (ushort)Step);
    }

    /// <summary>Reconstructs one block into the retained output buffer.</summary>
    /// <returns>The first rounded output byte.</returns>
    [Benchmark]
    public byte Reconstruct()
    {
        JpegInverseDct.Write(_coefficients, _steps, _samples, JpegDctOrder.Side, Precision);
        return _samples[0];
    }
}
