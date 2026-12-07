// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Audio;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures mono DVI4 packet encoding and decoding with reused buffers.</summary>
public class Dvi4AudioBenchmarks
{
    /// <summary>The input PCM samples.</summary>
    private short[] _samples = [];

    /// <summary>The reusable packet buffer.</summary>
    private byte[] _payload = [];

    /// <summary>The reusable decoded PCM buffer.</summary>
    private short[] _decoded = [];

    /// <summary>Gets or sets the number of input samples.</summary>
    [Params(160, 320, 65_536)]
    public int Samples { get; set; }

    /// <summary>Prepares a signal and one DVI4 payload for shared read and write benchmarks.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const float Frequency = 440F;
        const int SampleRate = 8_000;
        _samples = new short[Samples];
        _decoded = new short[Samples];
        _payload = new byte[Dvi4Audio.GetPayloadSize(Samples)];
        for (var index = 0; index < _samples.Length; index++)
        {
            _samples[index] = (short)(short.MaxValue * MathF.Sin(index * (MathF.Tau * Frequency / SampleRate)));
        }

        _ = Encode();
    }

    /// <summary>Encodes one payload into a caller-owned byte buffer.</summary>
    /// <returns>The predictor at the end of that packet.</returns>
    [Benchmark]
    public short Encode() => Dvi4Audio.Encode(_samples, _payload, default, CancellationToken.None).Predictor;

    /// <summary>Decodes one payload into a caller-owned sample buffer.</summary>
    /// <returns>The predictor at the end of that packet.</returns>
    [Benchmark]
    public short Decode() => Dvi4Audio.Decode(_payload, _decoded, CancellationToken.None).Predictor;
}
