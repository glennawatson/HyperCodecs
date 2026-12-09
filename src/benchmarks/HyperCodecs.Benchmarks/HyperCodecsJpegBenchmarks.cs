// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes JPEG frames with the same dimensions across coding processes.</summary>
public class HyperCodecsJpegBenchmarks
{
    /// <summary>The baseline Huffman discrete cosine transform fixture.</summary>
    private byte[] _baseline = [];

    /// <summary>The progressive Huffman discrete cosine transform fixture.</summary>
    private byte[] _progressive = [];

    /// <summary>The extended sequential 12-bit Huffman discrete cosine transform fixture.</summary>
    private byte[] _extended = [];

    /// <summary>The 16-bit lossless Huffman fixture with restart intervals.</summary>
    private byte[] _lossless = [];

    /// <summary>The caller-owned RGBA output reused for all frames.</summary>
    private byte[] _output = [];

    /// <summary>Loads the fixture bytes and creates the caller's output buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _baseline = File.ReadAllBytes(Path.Combine(fixtures, "image-baseline.jpg"));
        _progressive = File.ReadAllBytes(Path.Combine(fixtures, "image-progressive.jpg"));
        _extended = File.ReadAllBytes(Path.Combine(fixtures, "image-extended-12.jpg"));
        _lossless = File.ReadAllBytes(Path.Combine(fixtures, "image-lossless-16.jpg"));
        _output = new byte[ImageDecoders.GetSize(_baseline, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Reconstructs an interleaved baseline image.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeJpegBaseline() => Decode(_baseline);

    /// <summary>Reconstructs an image with spectral selection and successive approximation.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeJpegProgressive() => Decode(_progressive);

    /// <summary>Decodes 12-bit extended sequential grayscale data.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeJpegExtended() => Decode(_extended);

    /// <summary>Decodes 16-bit lossless RGB with restart markers.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeJpegLossless() => Decode(_lossless);

    /// <summary>Decodes one frame using the public image entry point.</summary>
    /// <param name="source">The encoded fixture.</param>
    /// <returns>The first output sample.</returns>
    private byte Decode(ReadOnlyMemory<byte> source)
    {
        _ = ImageDecoders.Decode(source, _output, CancellationToken.None);
        return _output[0];
    }
}
