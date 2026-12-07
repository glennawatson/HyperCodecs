// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Compat;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares both zlib paths with the same PNG filter traversal and IDAT writer.</summary>
public class HyperCodecsPngDeflateBenchmarks
{
    /// <summary>The pixel size of the thumbnail benchmark.</summary>
    private const int Thumbnail = 64;

    /// <summary>The pixel size of the inline-raster benchmark.</summary>
    private const int Inline = 512;

    /// <summary>The pixel size of the large-raster benchmark.</summary>
    private const int Large = 1536;

    /// <summary>The maximum IDAT payload size.</summary>
    private const int ChunkPayload = 16_384;

    /// <summary>The destination reused across operations.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The source pixels shared by both benchmarks.</summary>
    private byte[] _pixels = [];

    /// <summary>The reusable filter scratch space.</summary>
    private byte[] _scratch = [];

    /// <summary>The width of one scanline in bytes.</summary>
    private int _rowBytes;

    /// <summary>Gets or sets the height and width of the source raster in pixels.</summary>
    [Params(Thumbnail, Inline, Large)]
    public int Size { get; set; }

    /// <summary>Prepares the source and scratch space once for both paths.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 27_911;
        _rowBytes = Size * ImageSize.PixelBytes;
        _pixels = new byte[_rowBytes * Size];
        _scratch = new byte[_rowBytes + 1];
        new SeededRandom(Seed).NextBytes(_pixels);
    }

    /// <summary>Compresses the filtered samples using ZLibStream.</summary>
    /// <returns>The byte count of the IDAT chunks.</returns>
    [Benchmark(Baseline = true)]
    public int EncodeThroughStream()
    {
        _destination.ResetWrittenCount();
        PngDeflate.EncodeThroughStream(new(_pixels, _rowBytes), _scratch, _destination, ChunkPayload, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Compresses the filtered samples using the runtime's selected path.</summary>
    /// <returns>The byte count of the IDAT chunks.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        PngDeflate.Encode(new(_pixels, _rowBytes), _scratch, _destination, ChunkPayload, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
