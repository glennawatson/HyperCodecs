// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if ANDROID
using System.Buffers;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using HyperCodecs.Images;
using HyperCodecs.Platform;

namespace HyperCodecs.Benchmarks;

/// <summary>Compares Android's PNG path with the managed path using identical input and reused destinations.</summary>
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class AndroidSystemImageCodecsBenchmarks
{
    /// <summary>The managed input image.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The straight-alpha source raster.</summary>
    private byte[] _pixels = [];

    /// <summary>The reused pixel output of both decoders.</summary>
    private byte[] _decoded = [];

    /// <summary>The reused compressed output writer.</summary>
    private ArrayBufferWriter<byte> _destination = new();

    /// <summary>The dimensions associated with the current case.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width and height of the square image, in pixels.</summary>
    [Params(64, 512, 1024)]
    public int Side { get; set; }

    /// <summary>Builds the shared image before any measured invocation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 601;
        _size = new(Side, Side);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _decoded = new byte[_pixels.Length];
        new SeededRandom(Seed).NextBytes(_pixels);
        var input = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Png, _pixels, _size, input, CancellationToken.None);
        _encoded = input.WrittenMemory;
        _destination = new(input.WrittenCount * sizeof(ushort));
    }

    /// <summary>Reads the managed PNG using the managed decoder.</summary>
    /// <returns>The size of the decoded image.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Decode")]
    public ImageSize DecodeManaged() => ImageDecoders.Decode(_encoded, _decoded, CancellationToken.None);

    /// <summary>Reads the same PNG using the native decoder.</summary>
    /// <returns>The size of the decoded image.</returns>
    /// <exception cref="InvalidOperationException">The target device cannot run this native benchmark.</exception>
    [Benchmark]
    [BenchmarkCategory("Decode")]
    public ImageSize DecodeAndroid() => SystemImageCodecs.TryDecode(_encoded.Span, _decoded, out var size, out var reason, CancellationToken.None)
        ? size
        : throw new InvalidOperationException(reason);

    /// <summary>Writes the source raster using the managed encoder.</summary>
    /// <returns>The compressed output size in bytes.</returns>
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("Encode")]
    public int EncodeManaged()
    {
        _destination.ResetWrittenCount();
        ImageEncoders.Encode(ImageFileFormat.Png, _pixels, _size, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Writes the same raster using the native encoder.</summary>
    /// <returns>The compressed output size in bytes.</returns>
    /// <exception cref="InvalidOperationException">The target device cannot run this native benchmark.</exception>
    [Benchmark]
    [BenchmarkCategory("Encode")]
    public int EncodeAndroid()
    {
        _destination.ResetWrittenCount();
        return SystemImageCodecs.TryEncode(ImageFileFormat.Png, _pixels, _size, _destination, out var reason, CancellationToken.None)
            ? _destination.WrittenCount
            : throw new InvalidOperationException(reason);
    }
}
#endif
