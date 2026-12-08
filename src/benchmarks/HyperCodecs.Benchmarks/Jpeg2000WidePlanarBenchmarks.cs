// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures JPEG 2000 coding from native 38-bit samples.</summary>
public class Jpeg2000WidePlanarBenchmarks
{
    /// <summary>The width with a partial right tile.</summary>
    private const int Width = 129;

    /// <summary>The height with a partial bottom tile.</summary>
    private const int Height = 91;

    /// <summary>The native sample count.</summary>
    private const int Area = Width * Height;

    /// <summary>The bytes occupied by one unsigned 38-bit sample.</summary>
    private const int SampleBytes = 5;

    /// <summary>The reusable input samples.</summary>
    private readonly long[] _samples = new long[Area];

    /// <summary>The same native samples in big-endian packed form.</summary>
    private readonly byte[] _packed = new byte[Area * SampleBytes];

    /// <summary>The reusable native output.</summary>
    private readonly long[] _decoded = new long[Area];

    /// <summary>The reusable packed display output.</summary>
    private readonly byte[] _redGreenBlueAlpha = new byte[Area * ImageSize.PixelBytes];

    /// <summary>The writer reused across encode iterations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The coding and tile layout.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>The caller-provided plane descriptor.</summary>
    private Jpeg2000ComponentPlane _plane;

    /// <summary>The fixed input for the decoder benchmark.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>Gets or sets whether the benchmark uses the irreversible wavelet.</summary>
    [Params(false, true)]
    public bool Irreversible { get; set; }

    /// <summary>Builds detailed input and warms the reusable buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Levels = 2;
        const int TileSide = 65;
        const int Seed = 518;
        const int DetailBits = 34;
        const int Precision = Jpeg2000SamplePrecision.MaximumDeclaredBits;
        const long Midpoint = 1L << (Precision - 1);
        const long DetailMask = (1L << DetailBits) - 1;
        var random = new SeededRandom(Seed);
        random.NextBytes(MemoryMarshal.AsBytes(_samples.AsSpan()));
        for (var index = 0; index < _samples.Length; index++)
        {
            var sample = Midpoint + (_samples[index] & DetailMask);
            _samples[index] = sample;
            var start = index * SampleBytes;
            for (var field = SampleBytes - 1; field >= 0; field--)
            {
                _packed[start + field] = (byte)sample;
                sample >>= Jpeg2000SamplePrecision.ByteBits;
            }
        }

        _plane = new(new(Width, Height), 0, 0, 0, 1, 1, new(Precision, false));
        _options = Jpeg2000EncodingOptions.Default with
        {
            DecompositionLevels = Levels,
            TileSize = new(TileSide, TileSide),
            QuantizationStep = Irreversible ? Jpeg2000EncodeQuantization.MinimumStep : 0,
        };
        _ = Encode();
        _encoded = _output.WrittenMemory.ToArray();
        _ = EncodePacked();
        _ = Decode();
        _ = DecodeRedGreenBlueAlpha();
    }

    /// <summary>Encodes the native planar raster into a codestream.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodeWidePlanarCodestream(_samples, _plane.Size, [_plane], _options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Encodes the packed raster directly without building component planes.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodePacked()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodePackedCodestream(_packed, new(_plane.Size, 1, _plane.Precision.Bits), _options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Reconstructs the codestream without narrowing native values.</summary>
    /// <returns>The number of samples written.</returns>
    [Benchmark]
    public int Decode() => Jpeg2000Decoder.DecodeWidePlanar(_encoded.Span, _decoded, CancellationToken.None).SampleCount;

    /// <summary>Decodes and normalizes the wide native samples for display.</summary>
    /// <returns>The raster dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRedGreenBlueAlpha() => ImageDecoders.Decode(_encoded, _redGreenBlueAlpha, CancellationToken.None);
}
