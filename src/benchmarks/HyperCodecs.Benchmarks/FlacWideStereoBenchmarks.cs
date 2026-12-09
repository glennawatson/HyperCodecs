// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packet decoding for 33-bit FLAC stereo differences.</summary>
public class FlacWideStereoBenchmarks
{
    /// <summary>The FLAC mid-side assignment.</summary>
    private const int MidSide = 10;

    /// <summary>One full block and its SIMD tail.</summary>
    private const int Size = 4097;

    /// <summary>The first side coding with per-sample input.</summary>
    private const int Verbatim = (int)FlacWideStereoInput.Coding.Verbatim;

    /// <summary>The fixed predictor with Rice residuals.</summary>
    private const int Fixed = (int)FlacWideStereoInput.Coding.Fixed;

    /// <summary>The linear predictor with escaped residuals.</summary>
    private const int Linear = (int)FlacWideStereoInput.Coding.Linear;

    /// <summary>The reused PCM output.</summary>
    private readonly PcmBuffer _output = new();

    /// <summary>The reusable packet containing a complete frame.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The reused decoder and its planes.</summary>
    private AudioDecoder? _decoder;

    /// <summary>Gets or sets the type of side subframe to decode.</summary>
    [Params(Verbatim, Fixed, Linear)]
    public int Coding { get; set; }

    /// <summary>Warms the decoder, extended side plane and output buffer.</summary>
    /// <exception cref="InvalidDataException">The generated stream cannot be decoded.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var data = FlacWideStereoInput.Create(MidSide, (FlacWideStereoInput.Coding)Coding, Size, 1);
        using var stream = new MemoryStream(data.Encoded, writable: false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidDataException("The generated FLAC did not open.");
        _decoder = AudioDecoders.Create(container.Tracks[0]) ?? throw new InvalidDataException("The generated track has no decoder.");
        if (!container.ReadPacket(_packet))
        {
            throw new InvalidDataException("The generated FLAC has no packet.");
        }

        _decoder.Decode(_packet, _output);
    }

    /// <summary>Disposes the audio decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes the frame without growing its reusable storage.</summary>
    /// <returns>The number of PCM samples appended.</returns>
    [Benchmark]
    public int DecodePacket()
    {
        _output.Clear();
        Required.Value(_decoder).Decode(_packet, _output);
        return _output.Count;
    }
}
