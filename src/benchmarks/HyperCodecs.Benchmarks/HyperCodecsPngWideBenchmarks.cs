// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Writes padded sixteen-bit PNG input with all channel layouts.</summary>
public class HyperCodecsPngWideBenchmarks
{
    /// <summary>The number of pixel columns, with a partial SIMD group at the end.</summary>
    private const int Width = 1_921;

    /// <summary>The number of image rows.</summary>
    private const int Height = 257;

    /// <summary>The image dimensions.</summary>
    private static readonly ImageSize RasterSize = new(Width, Height);

    /// <summary>The reusable encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The prepared native words.</summary>
    private ushort[] _samples = [];

    /// <summary>The source distance between rows in words.</summary>
    private int _stride;

    /// <summary>Gets or sets the input layout.</summary>
    [ParamsAllValues]
    public Png16BitLayout Layout { get; set; }

    /// <summary>Gets or sets whether to use Adam7.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Prepares a deterministic gradient that uses both bytes of the samples.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Padding = 13;
        var channels = Layout switch
        {
            Png16BitLayout.Gray => 1,
            Png16BitLayout.GrayAlpha => sizeof(ushort),
            Png16BitLayout.RedGreenBlue => PackedRedGreenBlueSamples.PixelBytes,
            _ => ImageSize.PixelBytes,
        };
        _stride = (Width * channels) + Padding;
        _samples = new ushort[_stride * Height];
        for (var y = 0; y < Height; y++)
        {
            var row = _samples.AsSpan(y * _stride, Width * channels);
            for (var index = 0; index < row.Length; index++)
            {
                row[index] = (ushort)(((y + 1) * index) + index);
            }
        }
    }

    /// <summary>Writes a single PNG preserving the sixteen-bit words.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int Encode16()
    {
        _destination.ResetWrittenCount();
        PngEncoder.Encode16(_samples, RasterSize, _stride, Layout, Interlaced, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
