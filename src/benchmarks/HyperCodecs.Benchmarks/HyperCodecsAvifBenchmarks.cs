// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures AVIF metadata parsing, primary AV1 extraction, and monochrome pixel decode.</summary>
public class HyperCodecsAvifBenchmarks
{
    /// <summary>The encoded AVIF fixture.</summary>
    private byte[] _source = [];

    /// <summary>The reusable output for the compressed primary item.</summary>
    private byte[] _compressed = [];

    /// <summary>The encoded monochrome DC fixture.</summary>
    private byte[] _uniformImage = [];

    /// <summary>The encoded monochrome palette fixture.</summary>
    private byte[] _paletteImage = [];

    /// <summary>The reusable RGBA buffer of the larger monochrome fixture.</summary>
    private byte[] _pixels = [];

    /// <summary>Loads the independently encoded AVIF sample.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _source = File.ReadAllBytes(Path.Combine(fixtures, "image-avif-18x14.avif"));
        _compressed = new byte[AvifImages.GetPrimaryAv1ByteCount(_source, CancellationToken.None)];
        _uniformImage = File.ReadAllBytes(Path.Combine(fixtures, "image-avif-monochrome-dc.avif"));
        _paletteImage = File.ReadAllBytes(Path.Combine(fixtures, "image-avif-monochrome-palette.avif"));
        _pixels = new byte[ImageDecoders.GetSize(_uniformImage, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Reads the display width without touching the bitstream.</summary>
    /// <returns>The primary image width.</returns>
    [Benchmark]
    public int GetPrimarySize() => ImageDecoders.GetSize(_source, CancellationToken.None).Width;

    /// <summary>Copies the compressed primary item into a reused buffer.</summary>
    /// <returns>The number of compressed bytes copied.</returns>
    [Benchmark]
    public int CopyPrimaryAv1() => AvifImages.CopyPrimaryAv1(_source, _compressed, CancellationToken.None);

    /// <summary>Decodes a monochrome image predicted from the default DC sample.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeMonochromeAverage()
    {
        _ = ImageDecoders.Decode(_uniformImage, _pixels, CancellationToken.None);
        return _pixels[0];
    }

    /// <summary>Decodes a two-colour prediction palette and its arithmetic-coded index map.</summary>
    /// <returns>The first output sample.</returns>
    [Benchmark]
    public byte DecodeMonochromePalette()
    {
        _ = ImageDecoders.Decode(_paletteImage, _pixels, CancellationToken.None);
        return _pixels[0];
    }
}
