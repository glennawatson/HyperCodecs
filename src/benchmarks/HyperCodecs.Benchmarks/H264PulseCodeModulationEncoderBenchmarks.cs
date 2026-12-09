// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.H264;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures H.264 I_PCM gathering and emulation prevention with a reusable output buffer.</summary>
public class H264PulseCodeModulationEncoderBenchmarks
{
    /// <summary>A small square made of complete macroblocks.</summary>
    private const int Thumbnail = 64;

    /// <summary>A square whose final row and column of macroblocks need padding.</summary>
    private const int Cropped = 514;

    /// <summary>A picture large enough for more than one Level 5.1 High 10 slice.</summary>
    private const int MultipleSlices = 1_552;

    /// <summary>The generator seed for the input with infrequent zero sequences.</summary>
    private const int NoiseSeed = 0x264;

    /// <summary>The caller's buffer retained across benchmark iterations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>Input for the branch that copies samples without escaping most macroblocks.</summary>
    private VideoFrame _detailed = new(Thumbnail, Thumbnail, 0);

    /// <summary>Input for the branch that escapes zero sequences throughout the payload.</summary>
    private VideoFrame _zeros = new(Thumbnail, Thumbnail, 0);

    /// <summary>Gets or sets the picture width and height.</summary>
    [Params(Thumbnail, Cropped, MultipleSlices)]
    public int Side { get; set; }

    /// <summary>Creates both input distributions and grows the retained writer to fit the larger output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _detailed = new(Side, Side, 0);
        _zeros = new(Side, Side, 0);
        var random = new SeededRandom(NoiseSeed);
        random.NextBytes(_detailed.Y);
        random.NextBytes(_detailed.U);
        random.NextBytes(_detailed.V);
        H264PulseCodeModulationEncoder.Encode(_zeros, _output, CancellationToken.None);
    }

    /// <summary>Encodes detail whose macroblocks rarely contain start-code patterns.</summary>
    /// <returns>The output byte count.</returns>
    [Benchmark]
    public int EncodeDetailed()
    {
        _output.ResetWrittenCount();
        H264PulseCodeModulationEncoder.Encode(_detailed, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes runs of zeros to measure the emulation prevention path.</summary>
    /// <returns>The output byte count.</returns>
    [Benchmark]
    public int EncodeZeroPlanes()
    {
        _output.ResetWrittenCount();
        H264PulseCodeModulationEncoder.Encode(_zeros, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
