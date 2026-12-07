// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;
using Scan = HyperCodecs.Tests.CcittDamagedPageInput.Scan;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures PDF Group 3 decoding with the damaged-row policy enabled.</summary>
public class CcittDamagedPageBenchmarks
{
    /// <summary>The scan width, including a partial final byte.</summary>
    private const int Width = 1_729;

    /// <summary>The number of scan lines.</summary>
    private const int Height = 513;

    /// <summary>The interval between deliberately invalid rows.</summary>
    private const int DamageInterval = 19;

    /// <summary>The input bits and the reusable packed output.</summary>
    private byte[] _input = [];

    /// <summary>The reusable output span backing store.</summary>
    private byte[] _output = [];

    /// <summary>The raster and PDF options for the selected case.</summary>
    private CcittPdfFaxOptions _options;

    /// <summary>Gets or sets whether the input has periodic invalid rows.</summary>
    [Params(false, true)]
    public bool Damaged { get; set; }

    /// <summary>Gets or sets whether each row starts on a byte boundary.</summary>
    [Params(false, true)]
    public bool Aligned { get; set; }

    /// <summary>Builds a marked Group 3 workload and prepares the decode buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _options = new(new(Width, Height), 0, true, Aligned, true, false) { DamagedRowsBeforeError = (Height / DamageInterval) + 1 };
        var rows = new Scan[Height];
        const int Colors = 2;
        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] = Damaged && row % DamageInterval == 0 ? Scan.Damaged : (Scan)(row % Colors);
        }

        _input = CcittDamagedPageInput.Encode(rows, _options, CancellationToken.None);
        _output = new byte[_options.PackedByteCount];
    }

    /// <summary>Decodes the input and substitutes any damaged rows allowed by its budget.</summary>
    /// <returns>The number of output rows.</returns>
    [Benchmark]
    public int Decode() => CcittFax.DecodePdf(_input, _output, _options, CancellationToken.None);
}
