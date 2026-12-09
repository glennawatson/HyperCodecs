// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures indexed GIF decoding into a caller-owned RGBA canvas.</summary>
public class HyperCodecsGifBenchmarks
{
    /// <summary>The encoded GIF under test.</summary>
    private byte[] _source = [];

    /// <summary>The reusable output canvas.</summary>
    private byte[] _destination = [];

    /// <summary>Gets or sets the input GIF fixture.</summary>
    [Params("image-gif-benchmark.gif", "image-gif89a.gif")]
    public string FixtureName { get; set; } = string.Empty;

    /// <summary>Loads the encoded image and allocates the output once.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", FixtureName));
        _destination = new byte[GifImage.GetSize(_source, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the first GIF frame.</summary>
    /// <returns>The decoded logical screen size.</returns>
    [Benchmark]
    public ImageSize DecodeGif() => GifImage.Decode(_source, _destination, CancellationToken.None);
}
