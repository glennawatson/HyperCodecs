// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes short MPEG audio layer 1 and 2 clips with a decoder made once.</summary>
public class Mp2DecoderBenchmarks
{
    /// <summary>The packets of the file.</summary>
    private SoundClip? _clip;

    /// <summary>Gets or sets the file under test.</summary>
    [Params(
        "mp2-stereo-44100-192k.mp2",
        "mp2-joint-48000-64k.mp2",
        "mp2-mono-24000-48k.mp2",
        "mp2-built-dual-48000-384k.mp2",
        "mp1-stereo-44100-384k.mp1",
        "mp1-lsf-22050-128k.mp1")]
    public string Source { get; set; } = "mp2-stereo-44100-192k.mp2";

    /// <summary>Reads the packets of the file.</summary>
    [GlobalSetup]
    public void Setup() => _clip = SoundClip.Load(Source);

    /// <summary>Lets go of the decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _clip?.Dispose();

    /// <summary>Decodes every packet.</summary>
    /// <returns>The samples decoded.</returns>
    [Benchmark]
    public int DecodeAll() => Required.Value(_clip).Decode();
}
