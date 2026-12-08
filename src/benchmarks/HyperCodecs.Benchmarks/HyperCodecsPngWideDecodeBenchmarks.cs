// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Benchmarks;

/// <summary>Reads normal and Adam7 sixteen-bit PNGs into a reusable destination.</summary>
public class HyperCodecsPngWideDecodeBenchmarks
{
    /// <summary>An odd width exercises partial SIMD groups at the ends of scanlines.</summary>
    private const int Width = 1_921;

    /// <summary>The image height.</summary>
    private const int Height = 257;

    /// <summary>The dimensions of the generated images.</summary>
    private static readonly ImageSize RasterSize = new(Width, Height);

    /// <summary>The generated sixteen-bit PNG bytes.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The reused RGBA16 raster.</summary>
    private ushort[] _destination = [];

    /// <summary>Gets or sets the encoded channel layout.</summary>
    [ParamsAllValues]
    public Png16BitLayout Layout { get; set; }

    /// <summary>Gets or sets whether the PNG uses Adam7.</summary>
    [Params(false, true)]
    public bool Interlaced { get; set; }

    /// <summary>Encodes an image with values across both bytes of every sample.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var stride = Width * ((int)Layout + 1);
        var samples = new ushort[stride * Height];
        for (var y = 0; y < Height; y++)
        {
            var row = samples.AsSpan(y * stride, stride);
            for (var index = 0; index < row.Length; index++)
            {
                row[index] = (ushort)((y + 1) * (index + 1));
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.Encode16(samples, RasterSize, stride, Layout, Interlaced, writer, CancellationToken.None);
        _encoded = writer.WrittenMemory;
        _destination = new ushort[RasterSize.RedGreenBlueAlphaSampleCount];
    }

    /// <summary>Decodes PNG into straight RGBA16 without allocating the destination.</summary>
    /// <returns>The last decoded sample.</returns>
    [Benchmark]
    public ushort DecodeRedGreenBlueAlpha16()
    {
        _ = PngDecoder.DecodeRedGreenBlueAlpha16(_encoded, _destination, CancellationToken.None);
        return _destination[^1];
    }

    /// <summary>Converts sixteen-bit PNG samples directly into their packed byte raster.</summary>
    /// <returns>The last decoded byte.</returns>
    [Benchmark]
    public byte DecodeRaster()
    {
        var image = PngDecoder.OpenPacked(_encoded, CancellationToken.None);
        var output = MemoryMarshal.AsBytes(_destination.AsSpan());
        image.DecodeRaster(output, CancellationToken.None);
        return output[image.RasterByteCount - 1];
    }
}
