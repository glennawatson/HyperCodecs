// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Audio;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures companding of packet-size and file-size PCM buffers without growing the output.</summary>
public class G711EncoderBenchmarks
{
    /// <summary>The ITU-T G.711 nominal sample rate.</summary>
    private const int SampleRate = 8_000;

    /// <summary>The warm WAVE writer.</summary>
    private readonly ArrayBufferWriter<byte> _wave = new();

    /// <summary>The PCM source.</summary>
    private short[] _samples = [];

    /// <summary>The raw byte destination.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the number of samples in one input.</summary>
    [Params(160, 65_539)]
    public int Samples { get; set; }

    /// <summary>Gets or sets the companding law.</summary>
    [Params(G711Law.ALaw, G711Law.MuLaw)]
    public G711Law Law { get; set; }

    /// <summary>Builds a signal that visits multiple companding segments and warms the reusable writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const float Frequency = 440F;
        _samples = new short[Samples];
        _encoded = new byte[Samples];
        for (var index = 0; index < _samples.Length; index++)
        {
            _samples[index] = (short)(short.MaxValue * MathF.Sin(index * (MathF.Tau * Frequency / SampleRate)));
        }

        _ = Wave();
    }

    /// <summary>Writes the raw code words into the reused destination.</summary>
    /// <returns>The last written code word.</returns>
    [Benchmark]
    public byte Raw()
    {
        G711Encoder.Encode(_samples, _encoded, Law, CancellationToken.None);
        return _encoded[^1];
    }

    /// <summary>Writes a WAVE header and compands samples directly into the file buffer.</summary>
    /// <returns>The written file length.</returns>
    [Benchmark]
    public int Wave()
    {
        _wave.ResetWrittenCount();
        WaveEncoder.EncodeG711(_samples, SampleRate, 1, Law, _wave, CancellationToken.None);
        return _wave.WrittenCount;
    }
}
