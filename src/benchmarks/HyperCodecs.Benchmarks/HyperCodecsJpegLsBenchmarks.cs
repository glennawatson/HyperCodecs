// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG-LS scan reconstruction into caller-owned output buffers.</summary>
public class HyperCodecsJpegLsBenchmarks
{
    /// <summary>The line-interleaved RGB input.</summary>
    private byte[] _redGreenBlue = [];

    /// <summary>The eight-bit grey input.</summary>
    private byte[] _grey = [];

    /// <summary>The reusable RGB output.</summary>
    private byte[] _redGreenBlueOutput = [];

    /// <summary>The reusable grey output.</summary>
    private byte[] _greyOutput = [];

    /// <summary>Loads fixtures encoded by the independent FFmpeg codec.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        _redGreenBlue = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg-ls-line.jls"));
        _grey = File.ReadAllBytes(Path.Combine(fixtures, "image-jpeg-ls-gray.jls"));
        _redGreenBlueOutput = new byte[ImageDecoders.GetSize(_redGreenBlue, CancellationToken.None).RedGreenBlueAlphaByteCount];
        _greyOutput = new byte[ImageDecoders.GetSize(_grey, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes a line-interleaved colour image.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeJpegLsRedGreenBlue() => ImageDecoders.Decode(_redGreenBlue, _redGreenBlueOutput, CancellationToken.None);

    /// <summary>Decodes an eight-bit grey image.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeJpegLsGrey() => ImageDecoders.Decode(_grey, _greyOutput, CancellationToken.None);
}
