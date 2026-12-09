// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Netpbm;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Netpbm encoding from reusable RGBA8 input to a reusable writer.</summary>
public class NetpbmEncoderBenchmarks
{
    /// <summary>The width of a small thumbnail.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>The unaligned preview width.</summary>
    private const int PreviewWidth = 513;

    /// <summary>The width of a full-size image.</summary>
    private const int FullWidth = 1920;

    /// <summary>The width divided by the height.</summary>
    private const int AspectRatio = 2;

    /// <summary>The bytes reserved beyond the largest raster for its header.</summary>
    private const int HeaderAllowance = 128;

    /// <summary>The reused output writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The image dimensions for the current parameter.</summary>
    private ImageSize _size;

    /// <summary>The packed input raster.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the input width for the current benchmark.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Reserves input and output buffers before measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _ = _writer.GetSpan(_pixels.Length + HeaderAllowance);
    }

    /// <summary>Writes a P4 bitmap with thresholded 1-bit samples.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodePbm()
    {
        _writer.ResetWrittenCount();
        NetpbmEncoder.EncodePbm(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a P5 grayscale image.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodePgm()
    {
        _writer.ResetWrittenCount();
        NetpbmEncoder.EncodePgm(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a P7 RGB_ALPHA PAM image.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodePam()
    {
        _writer.ResetWrittenCount();
        NetpbmEncoder.EncodePam(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes a P6 PPM image, dropping the alpha channel.</summary>
    /// <returns>The encoded length.</returns>
    [Benchmark]
    public int EncodePpm()
    {
        _writer.ResetWrittenCount();
        NetpbmEncoder.EncodePpm(_pixels, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
