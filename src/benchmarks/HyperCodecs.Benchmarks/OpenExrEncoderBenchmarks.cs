// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.OpenExr;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures uncompressed OpenEXR encoding into a reused output buffer.</summary>
public class OpenExrEncoderBenchmarks
{
    /// <summary>A thumbnail width.</summary>
    private const int ThumbnailWidth = 32;

    /// <summary>A preview width that needs a scalar tail.</summary>
    private const int PreviewWidth = 513;

    /// <summary>A full-size image width.</summary>
    private const int FullWidth = 1920;

    /// <summary>The width divided by the height.</summary>
    private const int AspectRatio = 2;

    /// <summary>The deterministic input seed.</summary>
    private const int PixelSeed = 1861;

    /// <summary>The reused output writer.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The packed byte input.</summary>
    private byte[] _bytes = [];

    /// <summary>The packed FLOAT input.</summary>
    private float[] _floats = [];

    /// <summary>The image dimensions for the current parameter.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the raster width used by each benchmark.</summary>
    [Params(ThumbnailWidth, PreviewWidth, FullWidth)]
    public int Width { get; set; }

    /// <summary>Initializes the inputs and reserves the full output size outside the measurements.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Width, Width / AspectRatio);
        _bytes = new byte[_size.RedGreenBlueAlphaByteCount];
        new SeededRandom(PixelSeed).NextBytes(_bytes);
        _floats = new float[_bytes.Length];
        for (var index = 0; index < _floats.Length; index++)
        {
            _floats[index] = _bytes[index] / (float)byte.MaxValue;
        }

        _ = _writer.GetSpan(OpenExrEncoderHeader.Capacity + (_floats.Length * sizeof(float)) + (_size.Height * OpenExrEncoder.RowOverhead));
    }

    /// <summary>Normalizes, associates and writes an RGBA8 image.</summary>
    /// <returns>The encoded file length.</returns>
    [Benchmark]
    public int EncodeBytes()
    {
        _writer.ResetWrittenCount();
        OpenExrEncoder.Encode(_bytes, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Writes the source FLOAT samples without evaluating them.</summary>
    /// <returns>The encoded file length.</returns>
    [Benchmark]
    public int EncodeFloats()
    {
        _writer.ResetWrittenCount();
        OpenExrImages.Encode(_floats, _size, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }
}
