// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures continuous MQ, bypass, and fully terminated JPEG 2000 code-blocks in layered streams.</summary>
public class Jpeg2000BlockStyleBenchmarks
{
    /// <summary>The source dimensions and tile extent.</summary>
    private static readonly ImageSize Size = new(103, 79);

    /// <summary>The reused encoded buffer.</summary>
    private readonly ArrayBufferWriter<byte> _destination = new();

    /// <summary>The source, sized before each case.</summary>
    private int[] _samples = [];

    /// <summary>The decoded output buffer.</summary>
    private int[] _decoded = [];

    /// <summary>The source component's native layout.</summary>
    private Jpeg2000ComponentPlane _plane;

    /// <summary>The encode settings for the active style.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets the coding style.</summary>
    [Params(Jpeg2000BlockStyle.None, Jpeg2000BlockStyle.Bypass, Jpeg2000BlockStyle.All)]
    public Jpeg2000BlockStyle Style { get; set; }

    /// <summary>Prepares a nonuniform sixteen-bit source and warms the buffers.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 448;
        const int Levels = 2;
        const int Layers = 3;
        const int Tile = 47;
        const int BlockSide = 16;
        _samples = new int[Size.Width * Size.Height];
        _decoded = new int[_samples.Length];
        var random = new SeededRandom(Seed);
        foreach (ref var sample in _samples.AsSpan())
        {
            sample = random.Next(ushort.MaxValue + 1);
        }

        _plane = new(Size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.MaximumNativeBits, false));
        _options = new(Levels, new(Tile, Tile), default, Layers, 0) { CodeBlockSize = new(BlockSide, BlockSide), BlockStyle = Style };
        _ = Encode();
        _ = Decode();
    }

    /// <summary>Encodes the same native samples to a warmed buffer.</summary>
    /// <returns>The encoded size.</returns>
    [Benchmark]
    public int Encode()
    {
        _destination.ResetWrittenCount();
        Jpeg2000Encoder.EncodePlanarCodestream(_samples, Size, [_plane], _options, _destination, CancellationToken.None);
        return _destination.WrittenCount;
    }

    /// <summary>Decodes the three-layer stream into a reused buffer.</summary>
    /// <returns>The first reconstructed sample.</returns>
    [Benchmark]
    public int Decode()
    {
        _ = Jpeg2000Decoder.DecodePlanar(_destination.WrittenSpan, _decoded, CancellationToken.None);
        return _decoded[0];
    }
}
