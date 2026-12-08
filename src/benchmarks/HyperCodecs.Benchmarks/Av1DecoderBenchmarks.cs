// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Tests;
using HyperCodecs.Video.Av1;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures warmed AV1 palette reconstruction and whole-pixel inter prediction.</summary>
public class Av1DecoderBenchmarks
{
    /// <summary>A compressed single-picture packet.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>Receives a single reusable display frame.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>The decoder retaining its picture buffers.</summary>
    private Av1Decoder? _decoder;

    /// <summary>Gets or sets whether to decode an inter picture rather than a palette keyframe.</summary>
    [Params(false, true)]
    public bool Inter { get; set; }

    /// <summary>Generates a packet and primes the reference and output buffers.</summary>
    /// <exception cref="InvalidOperationException">The generated AV1 configuration could not be opened.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _decoder = Av1Decoder.Create(Av1DecoderFixtures.Track()) ?? throw new InvalidOperationException("The generated AV1 track did not open.");
        var key = Av1DecoderFixtures.Key(show: true, separate: false, CancellationToken.None);
        Av1DecoderFixtures.Load(_packet, key, 0, key: true);
        _ = DecodeFrame();
        if (!Inter)
        {
            _ = DecodeFrame(); // Warm the alternate reference buffer for repeated refreshing.
            return;
        }

        Av1DecoderFixtures.Load(_packet, Av1DecoderFixtures.Inter(translate: true), 1, key: false);
        _ = DecodeFrame();
    }

    /// <summary>Disposes the warmed AV1 decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes one packet and returns its output frame to the decoder.</summary>
    /// <returns>The decoded luma plane length.</returns>
    [Benchmark]
    public int DecodeFrame()
    {
        Required.Value(_decoder).Decode(_packet, _frames, CancellationToken.None);
        var frame = _frames[0];
        _frames.Clear();
        _decoder.Recycle(frame);
        return frame.Y.Length;
    }
}
