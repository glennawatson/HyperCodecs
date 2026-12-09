// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures direct-index GIF compression and RGBA palette discovery with reusable output.</summary>
public class GifEncoderBenchmarks
{
    /// <summary>The edge of a small icon.</summary>
    private const int IconEdge = 17;

    /// <summary>The edge of a larger indexed image.</summary>
    private const int ImageEdge = 513;

    /// <summary>The power-of-two palette size, including a transparent index.</summary>
    private const int Colours = 128;

    /// <summary>Capacity reserved for framing and palette bytes.</summary>
    private const int ExtraCapacity = 1_024;

    /// <summary>The reusable encoded output.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The input RGBA pixels.</summary>
    private byte[] _pixels = [];

    /// <summary>The pre-indexed equivalent of the RGBA pixels.</summary>
    private byte[] _indices = [];

    /// <summary>The pre-indexed RGB palette.</summary>
    private byte[] _palette = [];

    /// <summary>The dimensions for the benchmark case.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the image edge in pixels.</summary>
    [Params(IconEdge, ImageEdge)]
    public int Edge { get; set; }

    /// <summary>Creates equivalent indexed and RGBA images with a reusable destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _indices = new byte[Edge * Edge];
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        _palette = new byte[Colours * GifColours.EntryBytes];
        for (var index = 1; index < Colours; index++)
        {
            _palette[index * GifColours.EntryBytes] = (byte)index;
        }

        new SeededRandom(0x474946).NextBytes(_indices);
        for (var index = 0; index < _indices.Length; index++)
        {
            var colour = (byte)(_indices[index] & (Colours - 1));
            _indices[index] = colour;
            var offset = index * ImageSize.PixelBytes;
            _pixels[offset] = colour;
            _pixels[offset + ImageSize.PixelBytes - 1] = colour == 0 ? (byte)0 : byte.MaxValue;
        }

        _output = new(_pixels.Length + ExtraCapacity);
    }

    /// <summary>Writes the GIF from a validated index raster and palette.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeIndexed()
    {
        _output.ResetWrittenCount();
        GifEncoder.EncodeIndexed(_indices, _palette, 0, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Finds the exact palette and encodes the equivalent input RGBA raster.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeRedGreenBlueAlpha()
    {
        _output.ResetWrittenCount();
        GifEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
