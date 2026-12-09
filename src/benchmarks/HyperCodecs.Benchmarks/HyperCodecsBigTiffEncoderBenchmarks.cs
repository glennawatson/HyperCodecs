// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares classic and BigTIFF writing for the same unpacked RGBA8 samples.</summary>
public class HyperCodecsBigTiffEncoderBenchmarks
{
    /// <summary>A small single-strip raster edge.</summary>
    private const int IconEdge = 32;

    /// <summary>An image edge that produces multiple aligned strips.</summary>
    private const int ImageEdge = 512;

    /// <summary>An odd image edge that needs alignment bytes between rows.</summary>
    private const int OddEdge = 2_049;

    /// <summary>The reusable encoded output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The input pixels at the selected size.</summary>
    private byte[] _pixels = [];

    /// <summary>The selected input dimensions.</summary>
    private ImageSize _size;

    /// <summary>The source stream reused by the streaming benchmark.</summary>
    private MemoryStream _input = new();

    /// <summary>The destination stream reused by the streaming benchmark.</summary>
    private MemoryStream _output = new();

    /// <summary>Gets or sets the input edge in pixels.</summary>
    [Params(IconEdge, ImageEdge, OddEdge)]
    public int Edge { get; set; }

    /// <summary>Creates the raster and grows the writer outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const byte Sample = 0x7F;
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _pixels.AsSpan().Fill(Sample);
        BigTiffEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        _input.Dispose();
        _output.Dispose();
        _input = new(_pixels, writable: false);
        _output = new(_destination.WrittenCount);
    }

    /// <summary>Releases the benchmark streams.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _input.Dispose();
        _output.Dispose();
    }

    /// <summary>Writes a classic TIFF into the reused buffer.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark(Baseline = true)]
    public int EncodeClassicTiff()
    {
        _destination.ResetWrittenCount();
        TiffEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes a BigTIFF into the reused buffer.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeBigTiff()
    {
        _destination.ResetWrittenCount();
        BigTiffEncoder.Encode(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes BigTIFF Deflate strips to the reused buffer.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public int EncodeBigTiffDeflate()
    {
        _destination.ResetWrittenCount();
        BigTiffEncoder.EncodeDeflate(_pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes BigTIFF Deflate strips to a seekable stream in bounded blocks.</summary>
    /// <returns>The number of encoded bytes.</returns>
    [Benchmark]
    public async ValueTask<long> EncodeBigTiffDeflateStream()
    {
        _input.Position = 0;
        _output.Position = 0;
        await BigTiffEncoder.EncodeDeflateAsync(_input, _size, _output, CancellationToken.None).ConfigureAwait(false);
        return _output.Position;
    }
}
