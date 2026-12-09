// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG XS decoding into reused RGBA output.</summary>
public class JpegXsBenchmarks
{
    /// <summary>The lossless RCT codestream.</summary>
    private byte[] _lossless = [];

    /// <summary>The uniform-quantized RCT codestream.</summary>
    private byte[] _lossy = [];

    /// <summary>The reused RGBA destination.</summary>
    private byte[] _output = [];

    /// <summary>Loads the independently encoded fixtures.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _lossless = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg-xs-rgb-lossless.jxs"));
        _lossy = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg-xs-rgb-lossy.jxs"));
        _output = new byte[ImageDecoders.GetSize(_lossless, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the lossless image using horizontal and vertical inverse wavelets.</summary>
    /// <returns>The dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeLossless() => ImageDecoders.Decode(_lossless, _output, CancellationToken.None);

    /// <summary>Decodes the uniform-quantized image with raw packet coding.</summary>
    /// <returns>The dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeLossy() => ImageDecoders.Decode(_lossy, _output, CancellationToken.None);
}
