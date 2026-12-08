// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes MPEG-4 Part 2 clips: plain I and P pictures, B pictures, quarter sample motion, global motion, interlacing and error resilience tools.</summary>
public class Mpeg4DecoderBenchmarks
{
    /// <summary>The clip being decoded.</summary>
    private VideoClip? _clip;

    /// <summary>Gets or sets the fixture.</summary>
    [Params(
        "mpeg4-simple-ip.mp4",
        "mpeg4-bframes.mp4",
        "mpeg4-qpel.mp4",
        "mpeg4-mpeg-quant.mp4",
        "mpeg4-partitioned.mp4",
        "mpeg4-interlaced.avi",
        "mpeg4-gmc.avi")]
    public string Source { get; set; } = string.Empty;

    /// <summary>Reads the clip.</summary>
    [GlobalSetup]
    public void Setup() => _clip = VideoClip.Load(Source);

    /// <summary>Lets go of the clip.</summary>
    [GlobalCleanup]
    public void Cleanup() => _clip?.Dispose();

    /// <summary>Decodes every picture from the start.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int Decode() => Required.Value(_clip).Decode();
}
