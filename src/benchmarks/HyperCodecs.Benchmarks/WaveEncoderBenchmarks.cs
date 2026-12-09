// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Audio;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packed and converted WAVE output with reused buffers.</summary>
public class WaveEncoderBenchmarks
{
    /// <summary>The sample rate of the test files.</summary>
    private const int Rate = 48_000;

    /// <summary>The samples per frame.</summary>
    private const int Channels = 2;

    /// <summary>The output buffer for the direct writer.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The deterministic interleaved input.</summary>
    private float[] _samples = [];

    /// <summary>The same input as packed PCM.</summary>
    private byte[] _packed = [];

    /// <summary>The reusable source for the stream overload.</summary>
    private MemoryStream? _inputStream;

    /// <summary>The reusable destination for the stream overload.</summary>
    private MemoryStream? _outputStream;

    /// <summary>Gets or sets the frame count, spanning either a small buffer or more than one copy block.</summary>
    [Params(513, 16_511)]
    public int Frames { get; set; }

    /// <summary>Prepares samples and grows the reusable destinations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const float Frequency = 440F;
        _samples = new float[Frames * Channels];
        _packed = new byte[_samples.Length * sizeof(short)];
        for (var i = 0; i < _samples.Length; i++)
        {
            _samples[i] = MathF.Sin((i * MathF.Tau * Frequency) / (Rate * Channels));
        }

        WavePcm16.Quantize(_samples, _packed);
        _inputStream = new(_packed);
        _outputStream = new();
        _ = EncodeFloats();
        _ = EncodeStream();
    }

    /// <summary>Closes the temporary memory streams.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        Required.Value(_inputStream).Dispose();
        Required.Value(_outputStream).Dispose();
    }

    /// <summary>Writes the header and copies ready-to-store PCM.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public int EncodePacked()
    {
        _output.ResetWrittenCount();
        WaveEncoder.Encode(_packed, new(Rate, Channels, WaveSampleFormat.Pcm16), _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Quantizes amplitudes and writes directly to the output.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public int EncodeFloats()
    {
        _output.ResetWrittenCount();
        WaveEncoder.EncodePcm16(_samples, Rate, Channels, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes the packed audio through the bounded stream path.</summary>
    /// <returns>The file length.</returns>
    [Benchmark]
    public long EncodeStream()
    {
        Required.Value(_inputStream).Position = 0;
        Required.Value(_outputStream).Position = 0;
        WaveEncoder.Encode(Required.Value(_inputStream), Frames, new(Rate, Channels, WaveSampleFormat.Pcm16), Required.Value(_outputStream), CancellationToken.None);
        return Required.Value(_outputStream).Position;
    }
}
