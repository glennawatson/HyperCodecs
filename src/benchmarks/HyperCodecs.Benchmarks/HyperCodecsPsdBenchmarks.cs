// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes Photoshop composites into a reused output buffer.</summary>
public class HyperCodecsPsdBenchmarks
{
    /// <summary>The width of the image fixtures.</summary>
    private const int Width = 257;

    /// <summary>The height of the image fixtures.</summary>
    private const int Height = 193;

    /// <summary>The common output dimensions.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The reused packed output buffer.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The input uncompressed PSD.</summary>
    private byte[] _psd = [];

    /// <summary>The input PackBits PSB.</summary>
    private byte[] _psb = [];

    /// <summary>Loads the same RGB gradient saved as raw PSD and PackBits PSB.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _psd = File.ReadAllBytes(Path.Combine(fixtures, "image-photoshop-rgb-raw.psd"));
        _psb = File.ReadAllBytes(Path.Combine(fixtures, "image-photoshop-rgb-rle.psb"));
    }

    /// <summary>Decodes the uncompressed PSD composite.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeRawPsd()
    {
        _ = ImageDecoders.Decode(_psd, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes the PackBits PSB composite.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodePackBitsPsb()
    {
        _ = ImageDecoders.Decode(_psb, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
