// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures configurable JPEG 2000 transforms and layer packet emission.</summary>
public class HyperCodecsJpeg2000ConfiguredEncoderBenchmarks
{
    /// <summary>The width including a clipped tile.</summary>
    private const int Width = 161;

    /// <summary>The height including a clipped tile.</summary>
    private const int Height = 113;

    /// <summary>The dimensions of the deterministic raster.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The packed RGBA input.</summary>
    private readonly byte[] _pixels = new byte[Size.RedGreenBlueAlphaByteCount];

    /// <summary>The reusable output buffer.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new(Size.RedGreenBlueAlphaByteCount);

    /// <summary>The selected transform, precinct and layer settings.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets the number of encoded layers.</summary>
    [Params(1, 4)]
    public int QualityLayers { get; set; }

    /// <summary>Gets or sets whether to use irreversible wavelets and scalar quantization.</summary>
    [Params(false, true)]
    public bool Irreversible { get; set; }

    /// <summary>Initializes a detailed image and warms the writer and pooled storage.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int TileWidth = 71;
        const int TileHeight = 53;
        const int PrecinctWidth = 32;
        const int PrecinctHeight = 16;
        const int Levels = 3;
        const int QuantizationStep = 8;
        const int Seed = 2000;
        new SeededRandom(Seed).NextBytes(_pixels);
        _options = new(Levels, new(TileWidth, TileHeight), new(PrecinctWidth, PrecinctHeight), (ushort)QualityLayers, Irreversible ? QuantizationStep : 0);
        _ = EncodeJp2();
    }

    /// <summary>Encodes the configured JP2 file into the same writer.</summary>
    /// <returns>The number of bytes emitted.</returns>
    [Benchmark]
    public int EncodeJp2()
    {
        _destination.ResetWrittenCount();
        Jpeg2000Encoder.EncodeJp2(_pixels, Size, in _options, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }
}
