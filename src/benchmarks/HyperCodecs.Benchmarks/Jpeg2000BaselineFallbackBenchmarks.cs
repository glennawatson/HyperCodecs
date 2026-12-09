// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures selection and decoding of a JPX Baseline fallback.</summary>
public class Jpeg2000BaselineFallbackBenchmarks
{
    /// <summary>The JPX file with two layers and composition instructions.</summary>
    private byte[] _file = [];

    /// <summary>The reusable RGBA destination for the fallback.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether the selected codestream is fragmented.</summary>
    [Params(false, true)]
    public bool Scattered { get; set; }

    /// <summary>Builds a wrapper around a released grayscale codestream.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var raw = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"));
        var size = ImageDecoders.GetSize(raw, CancellationToken.None);
        _file = JpxBaselineFallbackInput.Wrap(raw, raw, size, Scattered, composed: true);
        _pixels = new byte[size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Finds the first layer and reads its dimensions.</summary>
    /// <returns>The size of the fallback image.</returns>
    [Benchmark]
    public ImageSize ReadFallbackSize() => ImageDecoders.GetSize(_file, CancellationToken.None);

    /// <summary>Decodes the first layer without parsing later codestreams.</summary>
    /// <returns>The size of the fallback image.</returns>
    [Benchmark]
    public ImageSize DecodeFallback() => ImageDecoders.Decode(_file, _pixels, CancellationToken.None);
}
