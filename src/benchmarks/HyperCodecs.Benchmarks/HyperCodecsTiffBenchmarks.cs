// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes TIFF strips and tiles into a reusable RGBA8 buffer.</summary>
public class HyperCodecsTiffBenchmarks
{
    /// <summary>The independently encoded LZW strip fixture.</summary>
    private byte[] _lzw = [];

    /// <summary>The independently encoded big-endian Deflate tile fixture.</summary>
    private byte[] _deflate = [];

    /// <summary>The independently encoded CIELAB tile fixture.</summary>
    private byte[] _lab = [];

    /// <summary>A buffer large enough for any tested page.</summary>
    private byte[] _output = [];

    /// <summary>Loads the sample pages and sizes the output buffer once.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _lzw = Load("image-lzw-le.tif");
        _deflate = Load("image-planar-deflate-tiled.tif");
        _lab = Load("image-cielab-tiled.tif");
        _output = new byte[Math.Max(PixelBytes(_lzw), Math.Max(PixelBytes(_deflate), PixelBytes(_lab)))];
    }

    /// <summary>Decodes an LZW-compressed RGB strip page.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeLzwStrips() => Decode(_lzw);

    /// <summary>Decodes a big-endian Deflate tile page with planar samples.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodePlanarDeflateTiles() => Decode(_deflate);

    /// <summary>Decodes CIELAB tiles and converts them to sRGB.</summary>
    /// <returns>The first red sample.</returns>
    [Benchmark]
    public byte DecodeCieLabTiles() => Decode(_lab);

    /// <summary>Reads the number of bytes needed for RGBA8.</summary>
    /// <param name="data">The encoded fixture.</param>
    /// <returns>The output byte length.</returns>
    private static int PixelBytes(byte[] data) => TiffImages.GetSize(data, 0, CancellationToken.None).RedGreenBlueAlphaByteCount;

    /// <summary>Loads a fixture alongside the benchmark executable.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The encoded TIFF.</returns>
    private static byte[] Load(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>Decodes a fixture into the shared output.</summary>
    /// <param name="data">The encoded fixture.</param>
    /// <returns>The first red sample.</returns>
    private byte Decode(byte[] data)
    {
        _ = TiffImages.Decode(data, 0, _output, CancellationToken.None);
        return _output[0];
    }
}
