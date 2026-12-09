// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures 64-bit high throughput and Part 1 coding of a detailed 32-bit image, whose subbands exceed the 32-bit high throughput path.</summary>
public class Jpeg2000HighThroughputWideBenchmarks
{
    /// <summary>The image side in samples.</summary>
    private const int Side = 256;

    /// <summary>The decomposition count.</summary>
    private const int Levels = 5;

    /// <summary>The sample precision.</summary>
    private const int Bits = 32;

    /// <summary>The image size.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The source samples.</summary>
    private readonly long[] _samples = new long[Side * Side];

    /// <summary>The decoded samples.</summary>
    private readonly long[] _decoded = new long[Side * Side];

    /// <summary>The reused encoder output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The single native plane.</summary>
    private Jpeg2000ComponentPlane[] _planes = [];

    /// <summary>The coding options.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>The encoded codestream for decoding.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets whether code-blocks use the high throughput coder instead of the Part 1 coder.</summary>
    [Params(false, true)]
    public bool HighThroughput { get; set; }

    /// <summary>Builds a smooth image with fine noise and warms every buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 0x1D3;
        const int NoiseBits = 12;
        var random = new SeededRandom(Seed);
        var maximum = (1L << Bits) - 1;
        for (var index = 0; index < _samples.Length; index++)
        {
            var smooth = ((index % Side) + (index / Side)) * (maximum / (Side + Side));
            _samples[index] = Math.Clamp(smooth + random.Next(1 << NoiseBits), 0, maximum);
        }

        _planes = [new(Size, 0, 0, 0, 1, 1, new(Bits, false))];
        _options = new(Levels, Size, default, 1, 0) { HighThroughput = HighThroughput };
        _ = Encode();
        _encoded = _destination.WrittenSpan.ToArray();
        _ = Decode();
    }

    /// <summary>Encodes the image into the warmed writer.</summary>
    /// <returns>The codestream length.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        Jpeg2000Encoder.EncodeWidePlanarCodestream(_samples, Size, _planes, _options, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Decodes the image through the 64-bit coefficient path.</summary>
    /// <returns>The sample count.</returns>
    [Benchmark]
    public int Decode() => Jpeg2000Decoder.DecodeWidePlanar(_encoded, _decoded, CancellationToken.None).SampleCount;
}
