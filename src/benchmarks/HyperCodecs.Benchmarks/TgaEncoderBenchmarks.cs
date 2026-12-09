// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Tga;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures TGA writing with a reused output buffer.</summary>
public class TgaEncoderBenchmarks
{
    /// <summary>The scalar-only image edge.</summary>
    private const int ScalarEdge = 3;

    /// <summary>The size of a medium image with a vector tail.</summary>
    private const int MediumEdge = 257;

    /// <summary>The size of a large image with a vector tail.</summary>
    private const int LargeEdge = 1_025;

    /// <summary>Capacity reserved for the TGA header, extension and footer.</summary>
    private const int MetadataCapacity = 1_024;

    /// <summary>The seed for the RGBA sample generator.</summary>
    private const int RandomSeed = 0x544741;

    /// <summary>The reusable encoded output.</summary>
    private ArrayBufferWriter<byte> _output = new();

    /// <summary>The packed RGBA input.</summary>
    private byte[] _pixels = [];

    /// <summary>The dimensions for this benchmark case.</summary>
    private ImageSize _size;

    /// <summary>Gets or sets the width and height of the square image.</summary>
    [Params(ScalarEdge, MediumEdge, LargeEdge)]
    public int Edge { get; set; }

    /// <summary>Gets or sets whether every pixel repeats the same value.</summary>
    [Params(false, true)]
    public bool RepeatedPixels { get; set; }

    /// <summary>Prepares deterministic input and reserves the complete output capacity.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _size = new(Edge, Edge);
        _pixels = new byte[_size.RedGreenBlueAlphaByteCount];
        if (!RepeatedPixels)
        {
            new SeededRandom(RandomSeed).NextBytes(_pixels);
        }

        // Reserve a count byte per pixel, an upper bound even with singleton packets.
        _output = new(_pixels.Length + (Edge * Edge) + MetadataCapacity);
    }

    /// <summary>Writes an uncompressed true-colour TGA 2.0 image.</summary>
    /// <returns>The byte length of the encoded file.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        TgaEncoder.Encode(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes a run-length encoded true-colour TGA 2.0 image.</summary>
    /// <returns>The byte length of the encoded file.</returns>
    [Benchmark]
    public int EncodeRunLength()
    {
        _output.ResetWrittenCount();
        TgaEncoder.EncodeRunLength(_pixels, _size, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
