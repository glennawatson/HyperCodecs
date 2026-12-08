// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG XL header reads and still-image decoding.</summary>
public class JpegXlBenchmarks
{
    /// <summary>The encoded lossless Modular image with an alpha channel.</summary>
    private byte[] _modular = [];

    /// <summary>The reusable packed RGBA destination.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads the independently encoded test images.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _modular = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg-xl-alpha.jxl"));
        _pixels = new byte[ImageDecoders.GetSize(_modular, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Reads the dimensions from the lossless image header.</summary>
    /// <returns>The stored dimensions.</returns>
    [Benchmark]
    public ImageSize ReadSize() => ImageDecoders.GetSize(_modular, CancellationToken.None);

    /// <summary>Decodes the lossless Modular image.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeModular() => ImageDecoders.Decode(_modular, _pixels, CancellationToken.None);
}
