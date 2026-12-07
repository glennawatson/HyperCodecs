// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native JPEG 2000 encoding and decoding with independently sampled planes.</summary>
public class Jpeg2000PlanarEncoderBenchmarks
{
    /// <summary>The reference width including a clipped right tile.</summary>
    private const int Width = 161;

    /// <summary>The reference height including a clipped bottom tile.</summary>
    private const int Height = 113;

    /// <summary>The divisor applied to both axes of the signed component.</summary>
    private const int Subsampling = 2;

    /// <summary>The unsigned full-resolution sample precision.</summary>
    private const int FullPrecision = 16;

    /// <summary>The signed reduced-resolution sample precision.</summary>
    private const int ReducedPrecision = 13;

    /// <summary>The sample count of the full-resolution plane.</summary>
    private const int FullArea = Width * Height;

    /// <summary>The sample count across both native planes.</summary>
    private const int SampleCount = FullArea + ((((Width - 1) / Subsampling) + 1) * (((Height - 1) / Subsampling) + 1));

    /// <summary>The reference, full-resolution dimensions.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The benchmark's source sample buffer.</summary>
    private readonly int[] _samples = new int[SampleCount];

    /// <summary>The destination for native decoding.</summary>
    private readonly int[] _decoded = new int[SampleCount];

    /// <summary>The reference plane layout and precisions.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes =
    [
        new(Size, 0, 0, 0, 1, 1, new(FullPrecision, false)),
        new(new(((Width - 1) / Subsampling) + 1, ((Height - 1) / Subsampling) + 1), FullArea, 0, 0, Subsampling, Subsampling, new(ReducedPrecision, true)),
    ];

    /// <summary>The reused encoder output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The fixed encoded input for the decoder benchmark.</summary>
    private ReadOnlyMemory<byte> _encoded;

    /// <summary>The chosen transform and packet layout.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets whether to use the 9/7 filter and quantization.</summary>
    [Params(false, true)]
    public bool Irreversible { get; set; }

    /// <summary>Initializes a deterministic detailed image and warms the output buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 541;
        const int TileWidth = 71;
        const int TileHeight = 53;
        const int Precinct = 32;
        const int Levels = 3;
        const int Layers = 2;
        const int Step = 4;
        var random = new SeededRandom(Seed);
        foreach (var plane in _planes)
        {
            var minimum = plane.Precision.Signed ? -plane.Precision.Midpoint : 0;
            var end = plane.SampleOffset + (plane.Size.Width * plane.Size.Height);
            for (var index = plane.SampleOffset; index < end; index++)
            {
                _samples[index] = minimum + random.Next(plane.Precision.Maximum + 1);
            }
        }

        _options = new(Levels, new(TileWidth, TileHeight), new(Precinct, Precinct), Layers, Irreversible ? Step : 0);
        _ = Encode();
        _encoded = _destination.WrittenMemory.ToArray();
        _ = Decode();
    }

    /// <summary>Writes the native codestream into the warmed writer.</summary>
    /// <returns>The number of codestream bytes emitted.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        Jpeg2000Encoder.EncodePlanarCodestream(_samples, Size, _planes, _options, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Decodes the native samples into the same caller-owned buffer.</summary>
    /// <returns>The count of reconstructed samples.</returns>
    [Benchmark]
    public int Decode() => Jpeg2000Decoder.DecodePlanar(_encoded.Span, _decoded, CancellationToken.None).SampleCount;
}
