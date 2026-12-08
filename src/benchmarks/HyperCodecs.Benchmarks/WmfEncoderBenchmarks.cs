// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Wmf;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes an embedded WMF bitmap while reusing the input and output buffers.</summary>
public class WmfEncoderBenchmarks
{
    /// <summary>The odd side length that exercises vector conversion and a scalar tail.</summary>
    private const int MediumSide = 257;

    /// <summary>The side length for sustained block conversion.</summary>
    private const int LargeSide = 1_025;

    /// <summary>The packed input pixels for the selected benchmark size.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions of the source raster.</summary>
    private ImageSize _size;

    /// <summary>The output buffer reused between operations.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>Gets or sets the side length of the input image.</summary>
    [Params(1, MediumSide, LargeSide)]
    public int Side { get; set; }

    /// <summary>Initializes repeatable source samples and preallocates the output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Side, Side);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(0).NextBytes(_pixels);
        _output = new(_pixels.Length + WmfEncoder.FileOverhead);
    }

    /// <summary>Writes one placeable WMF with a full-size RGB bitmap.</summary>
    /// <returns>The total length of the metafile.</returns>
    [Benchmark]
    public int EncodeWmf()
    {
        _output.ResetWrittenCount();
        WmfEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
