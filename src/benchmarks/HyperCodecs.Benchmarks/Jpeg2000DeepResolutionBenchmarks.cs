// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures Part 1 coding with sparse coarsest bands and position-ordered packets.</summary>
public class Jpeg2000DeepResolutionBenchmarks
{
    /// <summary>The width, with a clipped right tile.</summary>
    private const int Width = 65;

    /// <summary>The height, with a clipped bottom tile.</summary>
    private const int Height = 49;

    /// <summary>The native channel count used to exercise pooled precinct cursors.</summary>
    private const int Components = 8;

    /// <summary>The reusable interleaved input.</summary>
    private readonly byte[] _pixels = new byte[Width * Height * Components];

    /// <summary>The reusable codestream output.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The tile, precinct and progression settings.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>The irreversible layout with independently weighted subbands.</summary>
    private Jpeg2000EncodingOptions _weighted;

    /// <summary>Gets or sets the depth of the wavelet transform.</summary>
    [Params(7, Jpeg2000Header.MaximumDecodedLevels)]
    public int Levels { get; set; }

    /// <summary>Initializes the packed raster and warms the output and codec pool.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 615;
        const int Tile = 33;
        const int Precinct = 16;
        const int Layers = 2;
        const float CoarseStep = 0.5F;
        const float HorizontalStep = 2F;
        const float VerticalStep = 3F;
        const float DiagonalStep = 4F;
        new SeededRandom(Seed).NextBytes(_pixels);
        _options = new(Levels, new(Tile, Tile), new(Precinct, Precinct), Layers, 0) { Progression = Jpeg2000Progression.PositionComponentResolutionLayer };
        var steps = new float[1 + (Levels * Jpeg2000Subbands.DetailBands)];
        steps[0] = CoarseStep;
        for (var offset = 1; offset < steps.Length; offset += Jpeg2000Subbands.DetailBands)
        {
            steps[offset] = HorizontalStep;
            steps[offset + 1] = VerticalStep;
            steps[offset + Jpeg2000Tile.DiagonalBandIndex] = DiagonalStep;
        }

        _weighted = _options with { QuantizationStep = 1F, SubbandQuantizationSteps = steps };
        _ = Encode();
        _ = EncodeSubbands();
    }

    /// <summary>Writes a complete multiresolution codestream.</summary>
    /// <returns>The number of bytes in the codestream.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodePackedCodestream(_pixels, new(new(Width, Height), Components, Jpeg2000SamplePrecision.ByteBits), _options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }

    /// <summary>Writes an irreversible codestream with distinct scalar steps by orientation.</summary>
    /// <returns>The number of bytes in the codestream.</returns>
    [Benchmark]
    public int EncodeSubbands()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodePackedCodestream(_pixels, new(new(Width, Height), Components, Jpeg2000SamplePrecision.ByteBits), _weighted, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
