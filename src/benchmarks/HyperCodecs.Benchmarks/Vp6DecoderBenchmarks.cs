// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes On2 VP6 Flash Video files: a colour clip and a clip with an alpha plane.</summary>
public class Vp6DecoderBenchmarks
{
    /// <summary>The clip being decoded.</summary>
    private VideoClip? _clip;

    /// <summary>Gets or sets the fixture: a 6-picture range coded VP6F clip, a 4-picture Huffman coded VP6F clip, or a 6-picture VP6A clip with alpha.</summary>
    [Params("vp6f-built-clip.flv", "vp6f-built-huffman.flv", "vp6a-built-alpha.flv")]
    public string Source { get; set; } = string.Empty;

    /// <summary>Reads the clip.</summary>
    [GlobalSetup]
    public void Setup() => _clip = VideoClip.Load(Source);

    /// <summary>Lets go of the clip.</summary>
    [GlobalCleanup]
    public void Cleanup() => _clip?.Dispose();

    /// <summary>Decodes every picture from the start.</summary>
    /// <returns>The pictures decoded.</returns>
    /// <exception cref="InvalidOperationException">Setup has not run.</exception>
    [Benchmark]
    public int Decode() => (_clip ?? throw new InvalidOperationException("Setup has not run.")).Decode();
}
