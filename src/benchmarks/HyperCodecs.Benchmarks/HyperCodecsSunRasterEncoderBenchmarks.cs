// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.SunRaster;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures writing padded Sun rasterfiles to a reusable buffer.</summary>
public class HyperCodecsSunRasterEncoderBenchmarks
{
    /// <summary>The width of a thumbnail.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>The width of a preview that needs one pad byte per row.</summary>
    private const int PreviewWidth = 513;

    /// <summary>The width of a full-size image.</summary>
    private const int FullWidth = 1920;

    /// <summary>The ratio of width to height in the benchmarks.</summary>
    private const int AspectRatio = 2;

    /// <summary>The output buffer reused for each measurement.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The current packed RGBA input.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions of the current input.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the current input width.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Reserves reusable input and output memory before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        var rowBytes = SunRasterHeader.GetRowBytes(_size.Width, SunRasterHeader.TrueColorDepth);
        _ = _output.GetSpan(SunRasterHeader.HeaderBytes + (rowBytes * _size.Height));
    }

    /// <summary>Writes one standard BGR rasterfile through the image encoder entry point.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        ImageEncoders.Encode(ImageFileFormat.SunRaster, _pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
