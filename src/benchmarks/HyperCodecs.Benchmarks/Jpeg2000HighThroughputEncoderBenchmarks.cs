// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures T.814 high throughput cleanup encoding of a detailed image and of one dense code-block.</summary>
public class Jpeg2000HighThroughputEncoderBenchmarks
{
    /// <summary>The image side in samples.</summary>
    private const int Side = 256;

    /// <summary>The code-block side in samples.</summary>
    private const int BlockSide = 64;

    /// <summary>The decomposition count.</summary>
    private const int Levels = 5;

    /// <summary>The image size.</summary>
    private static readonly ImageSize Size = new(Side, Side);

    /// <summary>The source samples.</summary>
    private readonly int[] _samples = new int[Side * Side];

    /// <summary>The padded exponents of a dense block of uniform indices.</summary>
    private readonly int[] _exponents = new int[Jpeg2000HighThroughputEncodePadding.Area(BlockSide, BlockSide)];

    /// <summary>The padded MagSgn values of the same block.</summary>
    private readonly int[] _codes = new int[Jpeg2000HighThroughputEncodePadding.Area(BlockSide, BlockSide)];

    /// <summary>The cleanup segment output.</summary>
    private readonly byte[] _segment = new byte[BlockSide * BlockSide * sizeof(int) * 2];

    /// <summary>The decoded samples.</summary>
    private readonly int[] _decoded = new int[Side * Side];

    /// <summary>The reused encoder output.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The single native plane.</summary>
    private Jpeg2000ComponentPlane[] _planes = [];

    /// <summary>The coding options.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>The encoded codestream for decoding.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the sample precision.</summary>
    [Params(8, 16)]
    public int Bits { get; set; }

    /// <summary>Gets or sets whether code-blocks use the high throughput coder instead of the Part 1 coder.</summary>
    [Params(false, true)]
    public bool HighThroughput { get; set; }

    /// <summary>Builds a smooth image with fine noise and warms every buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 0x1D3;
        const int NoiseShift = 5;
        var random = new SeededRandom(Seed);
        var maximum = (1 << Bits) - 1;
        for (var index = 0; index < _samples.Length; index++)
        {
            var smooth = ((index % Side) + (index / Side)) * maximum / (Side + Side);
            _samples[index] = Math.Clamp(smooth + random.Next(maximum >> NoiseShift) - (maximum >> (NoiseShift + 1)), 0, maximum);
        }

        var plane = new Jpeg2000HighThroughputEncodePlane<int>(_exponents, _codes, BlockSide, BlockSide);
        for (var row = 0; row < BlockSide; row++)
        {
            var values = _codes.AsSpan(plane.RowStart(row), BlockSide);
            for (var column = 0; column < values.Length; column++)
            {
                values[column] = random.Next(maximum + 1) - (maximum >> 1);
            }

            _ = Jpeg2000HighThroughputEncodeBlock.Transform(values, _exponents.AsSpan(plane.RowStart(row), BlockSide));
        }

        _planes = [new(Size, 0, 0, 0, 1, 1, new(Bits, false))];
        _options = new(Levels, Size, default, 1, 0) { HighThroughput = HighThroughput };
        _ = Encode();
        _encoded = _destination.WrittenSpan.ToArray();
        _ = Decode();
        _ = EncodeBlock();
    }

    /// <summary>Encodes the image into the warmed writer.</summary>
    /// <returns>The codestream length.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        Jpeg2000Encoder.EncodePlanarCodestream(_samples, Size, _planes, _options, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Decodes the image.</summary>
    /// <returns>The sample count.</returns>
    [Benchmark]
    public int Decode() => Jpeg2000Decoder.DecodePlanar(_encoded, _decoded, CancellationToken.None).SampleCount;

    /// <summary>Encodes one dense 64-by-64 block of uniform indices as an high throughput cleanup segment.</summary>
    /// <returns>The segment length.</returns>
    [Benchmark]
    public int EncodeBlock() => Jpeg2000HighThroughputCleanupEncoder.Encode(new Jpeg2000HighThroughputEncodePlane<int>(_exponents, _codes, BlockSide, BlockSide), _segment, CancellationToken.None);
}
