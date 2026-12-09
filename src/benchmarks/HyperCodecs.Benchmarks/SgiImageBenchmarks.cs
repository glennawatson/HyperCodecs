// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes planar SGI images into reused packed pixels.</summary>
public class SgiImageBenchmarks
{
    /// <summary>The fixture width.</summary>
    private const int Width = 127;

    /// <summary>The fixture height.</summary>
    private const int Height = 97;

    /// <summary>The reused output image.</summary>
    private readonly byte[] _pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];

    /// <summary>Verbatim eight-bit RGB input.</summary>
    private byte[] _redGreenBlue = [];

    /// <summary>Run-length eight-bit RGBA input.</summary>
    private byte[] _redGreenBlueAlpha = [];

    /// <summary>Run-length sixteen-bit grayscale input.</summary>
    private byte[] _gray = [];

    /// <summary>Loads the samples encoded by FFmpeg.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _redGreenBlue = File.ReadAllBytes(Path.Combine(fixtures, "image-sgi-rgb-verbatim.sgi"));
        _redGreenBlueAlpha = File.ReadAllBytes(Path.Combine(fixtures, "image-sgi-rgba-rle.sgi"));
        _gray = File.ReadAllBytes(Path.Combine(fixtures, "image-sgi-gray16-rle.sgi"));
    }

    /// <summary>Interleaves verbatim RGB planes and adds opaque alpha.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeVerbatimRedGreenBlue() => ImageDecoders.Decode(_redGreenBlue, _pixels, CancellationToken.None);

    /// <summary>Expands RGBA runs and interleaves all four channels.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRunLengthRedGreenBlueAlpha() => ImageDecoders.Decode(_redGreenBlueAlpha, _pixels, CancellationToken.None);

    /// <summary>Expands sixteen-bit runs into eight-bit grayscale pixels.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRunLengthGray16() => ImageDecoders.Decode(_gray, _pixels, CancellationToken.None);
}
