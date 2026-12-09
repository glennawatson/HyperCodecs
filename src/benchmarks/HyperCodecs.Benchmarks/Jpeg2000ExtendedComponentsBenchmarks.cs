// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native encoding and decoding at the first two-byte component index.</summary>
public class Jpeg2000ExtendedComponentsBenchmarks
{
    /// <summary>The first component count that requires 16-bit component indices in marker segments.</summary>
    private const int Components = byte.MaxValue + sizeof(ushort);

    /// <summary>The width and height of each native plane.</summary>
    private const int Side = 8;

    /// <summary>The sample count in one plane.</summary>
    private const int Area = Side * Side;

    /// <summary>The full native test image.</summary>
    private readonly int[] _input = new int[Area * Components];

    /// <summary>The caller-owned result buffer for complete planes.</summary>
    private readonly int[] _output = new int[Area * Components];

    /// <summary>The independent native planes.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes = new Jpeg2000ComponentPlane[Components];

    /// <summary>The reusable codestream destination.</summary>
    private readonly ArrayBufferWriter<byte> _writer = new();

    /// <summary>The stable compressed input for decoding.</summary>
    private byte[] _source = [];

    /// <summary>Creates a detailed image with a component-specific quantizer at index 256.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int ExtendedPrecision = 12;
        const int Step = 17;
        for (var component = 0; component < Components; component++)
        {
            var bits = component == Components - 1 ? ExtendedPrecision : Jpeg2000SamplePrecision.ByteBits;
            _planes[component] = new(new(Side, Side), component * Area, 0, 0, 1, 1, new(bits, false));
        }

        for (var index = 0; index < _input.Length; index++)
        {
            _input[index] = (byte)((index * Step) + (index / Area));
        }

        _ = Encode();
        _source = _writer.WrittenSpan.ToArray();
    }

    /// <summary>Encodes the independent native planes into the reused writer.</summary>
    /// <returns>The codestream size.</returns>
    [Benchmark]
    public int Encode()
    {
        _writer.Clear();
        Jpeg2000Encoder.EncodePlanarCodestream(_input, new(Side, Side), _planes, Jpeg2000EncodingOptions.Default, _writer, CancellationToken.None);
        return _writer.WrittenCount;
    }

    /// <summary>Reconstructs complete native planes.</summary>
    /// <returns>The image and plane layout.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodePlanar() => Jpeg2000Decoder.DecodePlanar(_source, _output, CancellationToken.None);

    /// <summary>Reconstructs the same samples through the streaming row path.</summary>
    /// <returns>The number of samples delivered.</returns>
    [Benchmark]
    public int DecodeRows()
    {
        var count = 0;
        _ = Jpeg2000Decoder.DecodePlanarRows(
            _source,
            0,
            static (scoped Jpeg2000PlanarRow row, scoped ref int samples, CancellationToken _) => samples += row.Samples.Length,
            ref count,
            CancellationToken.None);
        return count;
    }
}
