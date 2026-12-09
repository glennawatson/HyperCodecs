// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures coding and packet staging for each marked, quality-layered Part 1 progression.</summary>
public class Jpeg2000PacketProgressionBenchmarks
{
    /// <summary>The full raster width, including an edge tile.</summary>
    private const int Width = 105;

    /// <summary>The full raster height, including an edge tile.</summary>
    private const int Height = 77;

    /// <summary>The sample spacing on both axes of the second plane.</summary>
    private const int Sampling = 2;

    /// <summary>The first plane's sample count.</summary>
    private const int FullArea = Width * Height;

    /// <summary>The reference dimensions shared by the workloads.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>The codestream output, reused across invocations.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The mixed-resolution source descriptors.</summary>
    private readonly Jpeg2000ComponentPlane[] _planes =
    [
        new(Size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false)),
        new(new(((Width - 1) / Sampling) + 1, ((Height - 1) / Sampling) + 1), FullArea, 0, 0, Sampling, Sampling, new(Jpeg2000SamplePrecision.ByteBits, true)),
    ];

    /// <summary>The original samples, set up outside the measurement.</summary>
    private int[] _samples = [];

    /// <summary>The encoder packet layout and quantizer settings.</summary>
    private Jpeg2000EncodingOptions _options;

    /// <summary>Gets or sets the order of emitted packets.</summary>
    [Params(
        Jpeg2000Progression.LayerResolutionComponentPosition,
        Jpeg2000Progression.ResolutionLayerComponentPosition,
        Jpeg2000Progression.ResolutionPositionComponentLayer,
        Jpeg2000Progression.PositionComponentResolutionLayer,
        Jpeg2000Progression.ComponentPositionResolutionLayer)]
    public Jpeg2000Progression Progression { get; set; }

    /// <summary>Gets or sets whether the source has no nonzero coefficients.</summary>
    [Params(false, true)]
    public bool EmptyPackets { get; set; }

    /// <summary>Prepares a two-plane image, cropped tiles and marked packet boundaries.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int Seed = 2842;
        const int Tile = 41;
        const int Levels = 2;
        const int Layers = 3;
        const int Precinct = 16;
        const int BlockWidth = 4;
        const int BlockHeight = 8;
        var reduced = _planes[1].Size;
        _samples = new int[FullArea + (reduced.Width * reduced.Height)];
        _samples.AsSpan(0, FullArea).Fill(_planes[0].Precision.Midpoint);
        if (!EmptyPackets)
        {
            var random = new SeededRandom(Seed);
            for (var index = 0; index < _samples.Length; index++)
            {
                _samples[index] = index < FullArea ? random.Next(byte.MaxValue + 1) : random.Next(byte.MaxValue + 1) + sbyte.MinValue;
            }
        }

        _options = new(Levels, new(Tile, Tile), new(Precinct, Precinct), Layers, 0)
        {
            Progression = Progression,
            PacketMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader,
            CodeBlockSize = new(BlockWidth, BlockHeight),
        };
        _ = Encode();
    }

    /// <summary>Encodes the stage-selected packet progression with SOP and EPH.</summary>
    /// <returns>The codestream byte count.</returns>
    [Benchmark]
    public int Encode()
    {
        _output.ResetWrittenCount();
        Jpeg2000Encoder.EncodePlanarCodestream(_samples, Size, _planes, _options, _output, CancellationToken.None);
        return _output.WrittenCount;
    }
}
