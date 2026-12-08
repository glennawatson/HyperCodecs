// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures the lossless unpacking of an independently encoded ALPH chunk.</summary>
public class WebpCompressedAlphaBenchmarks
{
    /// <summary>The separate alpha payload without RIFF framing.</summary>
    private ReadOnlyMemory<byte> _alpha;

    /// <summary>The implicit dimensions of the alpha image.</summary>
    private ImageSize _size;

    /// <summary>The caller's reusable RGBA canvas.</summary>
    private byte[] _output = [];

    /// <summary>Locates the compressed alpha chunk and allocates the caller's buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixture = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-webp-lossy.webp"));
        var layout = WebpContainer.Read(fixture, CancellationToken.None);
        _size = layout.Size;
        _alpha = fixture.AsMemory(layout.Alpha.Offset, layout.Alpha.Length);
        _output = new byte[_size.RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the separate alpha image into the reusable RGBA buffer.</summary>
    /// <returns>The final alpha value.</returns>
    [Benchmark]
    public byte DecodeCompressedAlpha()
    {
        WebpAlpha.Decode(_alpha.Span, _size, _output, CancellationToken.None);
        return _output[^1];
    }
}
