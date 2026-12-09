// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures planar ILBM decoding into a reused output buffer.</summary>
public class HyperCodecsIlbmBenchmarks
{
    /// <summary>The indexed ByteRun1 input.</summary>
    private byte[] _source = [];

    /// <summary>The packed RGBA destination.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads the Netpbm-encoded indexed fixture.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-ilbm-indexed.lbm"));
        _pixels = new byte[ImageDecoders.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes a ByteRun1 image with word-padded plane rows.</summary>
    /// <returns>The red sample of the first pixel.</returns>
    [Benchmark]
    public byte DecodeIndexedByteRun1()
    {
        _ = ImageDecoders.Decode(_source, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
