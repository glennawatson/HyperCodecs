// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures decoding independently encoded JBIG1 stripes into a reused RGBA8 buffer.</summary>
public class JbigImageBenchmarks
{
    /// <summary>The encoded JBIG1 fixture.</summary>
    private byte[] _source = [];

    /// <summary>The reusable caller-owned pixel output.</summary>
    private byte[] _destination = [];

    /// <summary>Loads the image and prepares its output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jbig-three-line.jbg"));
        _destination = new byte[JbigImages.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes a striped JBIG1 image with the three-line template.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeThreeLine()
    {
        _ = JbigImages.Decode(_source, _destination, CancellationToken.None);
        return _destination[0];
    }
}
