// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Flac;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native FLAC writing into a reused output buffer.</summary>
public class FlacEncoderBenchmarks
{
    /// <summary>The samples per channel, including four full blocks and a partial block.</summary>
    private const int Frames = 16_511;

    /// <summary>The audio rate in hertz.</summary>
    private const int Rate = 48_000;

    /// <summary>The channel count in a stereo input.</summary>
    private const int Stereo = 2;

    /// <summary>The channel count in a surround input.</summary>
    private const int Surround = 6;

    /// <summary>The bit depth of the mono input.</summary>
    private const int MonoDepth = 16;

    /// <summary>The bit depth of the correlated multichannel inputs.</summary>
    private const int ToneDepth = 24;

    /// <summary>The bit depth of the incompressible stereo input.</summary>
    private const int NoiseDepth = 32;

    /// <summary>The reused destination.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The mono tone.</summary>
    private int[] _mono = [];

    /// <summary>The correlated stereo tones.</summary>
    private int[] _stereo = [];

    /// <summary>The correlated surround tones.</summary>
    private int[] _surround = [];

    /// <summary>The full-width random samples.</summary>
    private int[] _noise = [];

    /// <summary>Creates the sources and warms the destination to the largest output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _mono = FlacEncoderInput.Tone(Frames, 1, MonoDepth);
        _stereo = FlacEncoderInput.Tone(Frames, Stereo, ToneDepth);
        _surround = FlacEncoderInput.Tone(Frames, Surround, ToneDepth);
        _noise = FlacEncoderInput.Noise(Frames, Stereo, NoiseDepth, 0x464C4143);
        _ = EncodeNoise();
        _ = EncodeSurround();
    }

    /// <summary>Writes a mono signal using fixed prediction.</summary>
    /// <returns>The output size.</returns>
    [Benchmark]
    public int EncodeMono() => Encode(_mono, 1, MonoDepth);

    /// <summary>Writes correlated stereo with alternative channel assignments.</summary>
    /// <returns>The output size.</returns>
    [Benchmark]
    public int EncodeStereo() => Encode(_stereo, Stereo, ToneDepth);

    /// <summary>Writes the channel planes for a six-channel signal.</summary>
    /// <returns>The output size.</returns>
    [Benchmark]
    public int EncodeSurround() => Encode(_surround, Surround, ToneDepth);

    /// <summary>Writes full-width noise that is not helped by prediction.</summary>
    /// <returns>The output size.</returns>
    [Benchmark]
    public int EncodeNoise() => Encode(_noise, Stereo, NoiseDepth);

    /// <summary>Encodes with the reusable output buffer.</summary>
    /// <param name="pcm">The interleaved samples.</param>
    /// <param name="channels">The number of channels.</param>
    /// <param name="depth">The valid bits per sample.</param>
    /// <returns>The output size.</returns>
    private int Encode(ReadOnlySpan<int> pcm, int channels, int depth)
    {
        _writer.ResetWrittenCount();
        FlacEncoder.Encode(pcm, Rate, channels, depth, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
