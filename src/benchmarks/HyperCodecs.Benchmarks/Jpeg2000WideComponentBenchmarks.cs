// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native JPEG 2000 decoding beyond four components.</summary>
public class Jpeg2000WideComponentBenchmarks
{
    /// <summary>The output reused by both decode benchmarks.</summary>
    private int[] _output = [];

    /// <summary>A five-component, 16-bit JPX file with CMYK and opacity.</summary>
    private byte[] _cyanMagentaYellowBlackWithOpacity = [];

    /// <summary>A layered 32-component codestream with distinct sample grids.</summary>
    private byte[] _sampled = [];

    /// <summary>The destination for the layout reader.</summary>
    private Jpeg2000ComponentPlane[] _planes = [];

    /// <summary>Encodes both test images and reserves reusable output space.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _cyanMagentaYellowBlackWithOpacity = CreateCyanMagentaYellowBlackWithOpacity();
        _sampled = CreateSampled();
        _planes = new Jpeg2000ComponentPlane[Jpeg2000Decoder.MaximumComponents];
        var cyanMagentaYellowBlack = Jpeg2000Decoder.GetPlanarInformation(_cyanMagentaYellowBlackWithOpacity, _planes, CancellationToken.None);
        var sampled = Jpeg2000Decoder.GetPlanarInformation(_sampled, _planes, CancellationToken.None);
        _output = new int[Math.Max(cyanMagentaYellowBlack.SampleCount, sampled.SampleCount)];
    }

    /// <summary>Reads all 32 component descriptors without decoding.</summary>
    /// <returns>The image layout and total sample count.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation ReadSampledLayout() => Jpeg2000Decoder.GetPlanarInformation(_sampled, _planes, CancellationToken.None);

    /// <summary>Decodes the CMYK inks and straight opacity at their native precision.</summary>
    /// <returns>The common dimensions and 16-bit sample count.</returns>
    [Benchmark]
    public Jpeg2000ComponentInformation DecodeCyanMagentaYellowBlackWithOpacity() => Jpeg2000Decoder.DecodeComponents(_cyanMagentaYellowBlackWithOpacity, _output, CancellationToken.None);

    /// <summary>Decodes all 32 planes without upsampling.</summary>
    /// <returns>The reference-grid dimensions and native sample count.</returns>
    [Benchmark]
    public Jpeg2000PlanarInformation DecodeSampled() => Jpeg2000Decoder.DecodePlanar(_sampled, _output, CancellationToken.None);

    /// <summary>Creates the byte-first input typical of a native PDF image.</summary>
    /// <returns>The wrapped JPX file.</returns>
    private static byte[] CreateCyanMagentaYellowBlackWithOpacity()
    {
        const int Width = 139;
        const int Height = 93;
        const int Channels = 5;
        const int Tile = 64;
        const int Seed = 1567;
        var bytes = new byte[Width * Height * Channels * sizeof(ushort)];
        var random = new SeededRandom(Seed);
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)random.Next(byte.MaxValue + 1);
        }

        var layout = new Jpeg2000PackedLayout(new(Width, Height), Channels, Jpeg2000SamplePrecision.WordBits);
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(Tile, Tile) };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CyanMagentaYellowBlack, Jpeg2000AlphaAssociation.Straight, default);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(bytes, layout, options, file, writer, CancellationToken.None);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Creates position-ordered packets for distinct component grids and odd tile edges.</summary>
    /// <returns>The raw Part 1 codestream.</returns>
    private static byte[] CreateSampled()
    {
        const int Width = 139;
        const int Height = 93;
        const int Tile = 57;
        const int Levels = 3;
        const ushort Layers = 2;
        const byte Half = 2;
        const byte Quarter = 4;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(Tile, Tile), Levels, Layers, Jpeg2000Progression.PositionComponentResolutionLayer, true, true);
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> pattern = [new(1, 1), new(Half, 1), new(Quarter, Half)];
        Span<Jpeg2000SubsampledInputSampling> grids = stackalloc Jpeg2000SubsampledInputSampling[Jpeg2000Header.MaximumNativeComponents];
        for (var component = 0; component < grids.Length; component++)
        {
            grids[component] = pattern[component % pattern.Length];
        }

        return Jpeg2000SubsampledInput.Build(shape, grids, CancellationToken.None);
    }
}
